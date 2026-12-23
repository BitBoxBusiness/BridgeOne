using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BridgeOne;

/// <summary>Spricht mit dem mitgelieferten offiziellen Codex-Programm von OpenAI (codex app-server).</summary>
sealed class CodexClient : IAsyncDisposable
{
    readonly Process process;
    readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode?>> pending = new();
    readonly SemaphoreSlim writeLock = new(1, 1);
    int nextId;

    public event Action<string, JsonNode>? Notified;
    public Task Exited { get; }

    CodexClient(Process process)
    {
        this.process = process;
        _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        Exited = Task.Run(ReadLoop);
    }

    public static async Task<CodexClient> StartAsync(bool drawing = false, string account = "", CancellationToken cancel = default)
    {
        if (!File.Exists(Paths.Codex))
            throw new BridgeException("BridgeOne ist noch nicht fertig eingerichtet. Bitte BridgeOne einmal öffnen.");
        var info = new ProcessStartInfo(Paths.Codex)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Paths.Images(),
        };
        info.ArgumentList.Add("app-server");
        // Codex darf hier keine Befehle ausführen. Bilder entstehen nur über create_image, damit die Bildgrenze immer gilt.
        string[] disabled = ["shell_tool", "apps", "plugins", "multi_agent", "goals", "shell_snapshot"];
        foreach (var off in drawing ? disabled : [.. disabled, "image_generation"])
        {
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add($"features.{off}=false");
        }
        // Keine API-Keys: Alles aus der Umgebung entfernen, was Codex am ChatGPT-Abo vorbeileiten könnte.
        foreach (var name in info.Environment.Keys.ToList())
            if (name.StartsWith("OPENAI_", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("AZURE_OPENAI_", StringComparison.OrdinalIgnoreCase)
                || (name.StartsWith("CODEX_", StringComparison.OrdinalIgnoreCase)
                    && !name.Equals("CODEX_HOME", StringComparison.OrdinalIgnoreCase)))
                info.Environment.Remove(name);
        // Claude reicht nicht alle Variablen weiter. Fenster und Claude-Teil müssen aber denselben Login sehen.
        if (!info.Environment.ContainsKey("CODEX_HOME")
            && Environment.GetEnvironmentVariable("CODEX_HOME", EnvironmentVariableTarget.User) is { Length: > 0 } home)
            info.Environment["CODEX_HOME"] = home;
        // Ein weiteres Konto hat seinen eigenen Codex-Ordner. Dort speichert Codex Anmeldung und Gespräche getrennt vom Hauptkonto.
        if (Accounts.Home(account) is { } own)
        {
            Directory.CreateDirectory(own);
            info.Environment["CODEX_HOME"] = own;
        }

        var started = Process.Start(info) ?? throw new BridgeException("Codex konnte nicht gestartet werden.");
        ChildGuard.Attach(started);
        var client = new CodexClient(started);
        try
        {
            await client.Request("initialize", new JsonObject
            {
                ["clientInfo"] = new JsonObject { ["name"] = "BridgeOne", ["title"] = "BridgeOne", ["version"] = "1.4.0" },
                ["capabilities"] = new JsonObject { ["experimentalApi"] = true }, // nötig für excludeTurns und thread/turns/list
            }, 45, cancel);
            await client.Send(new JsonObject { ["method"] = "initialized" });
            return client;
        }
        catch { await client.DisposeAsync(); throw; }
    }

    public async Task<JsonNode?> Request(string method, JsonNode? parameters, int seconds = 30, CancellationToken cancel = default)
    {
        var id = Interlocked.Increment(ref nextId);
        var done = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = done;
        try
        {
            if (Exited.IsCompleted) throw new BridgeException("Codex wurde unerwartet beendet.");
            await Send(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters });
            return await done.Task.WaitAsync(TimeSpan.FromSeconds(seconds), cancel);
        }
        catch (TimeoutException) { throw new BridgeException("Codex antwortet nicht. Bitte noch einmal versuchen."); }
        finally { pending.TryRemove(id, out _); }
    }

    async Task Send(JsonObject message)
    {
        await writeLock.WaitAsync();
        try
        {
            await process.StandardInput.WriteLineAsync(message.ToJsonString());
            await process.StandardInput.FlushAsync();
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
        { throw new BridgeException("Codex wurde unerwartet beendet."); }
        finally { writeLock.Release(); }
    }

    async Task ReadLoop()
    {
        try
        {
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                JsonNode? message;
                try { message = JsonNode.Parse(line); } catch (JsonException) { continue; }
                if (message is not JsonObject) continue;
                if ((string?)message["method"] is { } method)
                {
                    if (message["id"] is { } requestId)
                        // Rückfragen (z. B. Befehl ausführen) lehnt BridgeOne immer ab.
                        await Send(new JsonObject
                        {
                            ["id"] = requestId.DeepClone(),
                            ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Not supported by BridgeOne" },
                        });
                    else Notified?.Invoke(method, message["params"] ?? new JsonObject());
                }
                else if (message["id"] is JsonValue v && v.TryGetValue<int>(out var id) && pending.TryGetValue(id, out var done))
                {
                    if (message["error"] is { } error) done.TrySetException(new CodexError((string?)error["message"] ?? "Unbekannter Fehler"));
                    else done.TrySetResult(message["result"]);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or BridgeException) { }
        foreach (var p in pending.Values) p.TrySetException(new BridgeException("Codex wurde unerwartet beendet."));
    }

    /// <summary>Lässt Codex die Unterhaltung zu Ende speichern und beendet es dann.</summary>
    public async ValueTask DisposeAsync()
    {
        try { process.StandardInput.Close(); } catch (Exception e) when (e is IOException or InvalidOperationException) { }
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4)); }
        catch (TimeoutException) { try { process.Kill(entireProcessTree: true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
        process.Dispose();
    }
}

class CodexError(string message) : Exception(message);

record Account(string Email, string Plan);

/// <summary>Ein Zeitfenster des Abo-Kontingents, z. B. 5 Stunden oder eine Woche.</summary>
record UsageWindow(int Minutes, double Used, DateTimeOffset? Reset);

static class ChatGpt
{
    public static string NotLoggedIn(string account) =>
        $"Das ChatGPT-Konto „{Accounts.Load().Find(account)?.Name}“ ist nicht angemeldet. Der Nutzer muss BridgeOne öffnen und sich dort anmelden.";

    /// <summary>Steht in jeder Meldung über ein leeres Kontingent. Claude soll es nicht über das Konto eines anderen Projekts umgehen.</summary>
    public const string WithoutChatGpt = " Mach bis dahin ohne ChatGPT weiter und nimm dafür kein anderes Projekt.";

    /// <summary>Wie viel vom Abo-Kontingent verbraucht ist. Nur zur Anzeige.</summary>
    public static async Task<List<UsageWindow>> ReadUsage(CodexClient codex, CancellationToken cancel = default)
    {
        var limits = (await codex.Request("account/rateLimits/read", null, 30, cancel))?["rateLimits"];
        return new[] { limits?["primary"], limits?["secondary"] }.OfType<JsonObject>().Where(w => w["usedPercent"] is not null)
            .Select(w => new UsageWindow((int?)w["windowDurationMins"] ?? 0, Math.Clamp((double)w["usedPercent"]!, 0, 100),
                (long?)w["resetsAt"] is { } at ? DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime() : null)).ToList();
    }

    /// <summary>null = nicht angemeldet. Anmeldungen ohne ChatGPT-Abo (API-Key usw.) lösen einen Fehler aus.</summary>
    public static async Task<Account?> ReadAccount(CodexClient codex, CancellationToken cancel = default)
    {
        JsonNode? result;
        try { result = await codex.Request("account/read", new JsonObject { ["refreshToken"] = false }, 40, cancel); }
        catch (CodexError) { throw new BridgeException("ChatGPT ist gerade nicht erreichbar. Prüfe deine Internetverbindung."); }
        if (result?["account"] is not JsonObject account) return null;
        if ((string?)account["type"] != "chatgpt") throw new WrongLogin();
        return new Account((string?)account["email"] ?? "", (string?)account["planType"] ?? "unknown");
    }

    public class WrongLogin() : BridgeException(
        "Codex ist auf diesem PC mit einem API-Key statt mit deinem ChatGPT-Abo angemeldet. " +
        "Damit könnten Kosten entstehen, deshalb macht BridgeOne nichts. Öffne BridgeOne und melde dich mit ChatGPT an.");

    /// <summary>Bricht ab, sobald ein Bild etwas über das Abo hinaus kosten könnte. Im Zweifel: kein Bild.</summary>
    public static async Task EnsureNoExtraCost(CodexClient codex, Account account, CancellationToken cancel)
    {
        if (account.Plan.Contains("usage_based") || account.Plan == "hc_consumption")
            throw new BridgeException("Dein ChatGPT-Tarif rechnet nach Verbrauch ab. Damit entstünden Extrakosten, deshalb macht BridgeOne nichts.");
        JsonNode? result = null;
        for (var attempt = 0; attempt < 2 && result is null; attempt++)
            try { result = await codex.Request("account/rateLimits/read", null, 30, cancel); }
            catch (CodexError) { if (attempt == 0) await Task.Delay(1500, cancel); }
        if (result is null)
            throw new BridgeException("BridgeOne konnte nicht prüfen, ob dein Abo-Kontingent noch reicht. Um Extrakosten zu vermeiden, wurde kein Bild erstellt. Bitte später noch einmal versuchen.");

        var limits = result["rateLimits"];
        var credits = (bool?)limits?["credits"]?["hasCredits"] == true || (bool?)limits?["credits"]?["unlimited"] == true;
        var windows = new[] { limits?["primary"], limits?["secondary"] }.OfType<JsonObject>().ToList();
        // Mit gekauftem Guthaben etwas früher stoppen, damit ein Auftrag nicht mittendrin ins Guthaben rutscht.
        var full = windows.Where(w => (double?)w["usedPercent"] >= (credits ? 95 : 100)).ToList();
        var allowed = (bool?)result["ordinaryUsageAllowed"];
        if (allowed == false || full.Count > 0 || limits?["rateLimitReachedType"] is not null)
        {
            var reset = full.Select(w => (long?)w["resetsAt"]).Max();
            var when = reset is { } r ? $" Wieder frei ab {DateTimeOffset.FromUnixTimeSeconds(r).ToLocalTime():dd.MM. HH:mm} Uhr." : "";
            throw new BridgeException("Das Kontingent deines ChatGPT-Abos ist aufgebraucht. BridgeOne nutzt kein gekauftes Guthaben, deshalb wurde nichts an ChatGPT geschickt." + when + WithoutChatGpt);
        }
        if (allowed is null && windows.Count == 0 && credits)
            throw new BridgeException("BridgeOne konnte nicht sicher erkennen, ob das Bild im Abo enthalten ist. Um Extrakosten zu vermeiden, wurde keins erstellt.");
    }

    public static async Task<Account> Login(CodexClient codex, Action<string> openBrowser, CancellationToken cancel)
    {
        var completed = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnNote(string method, JsonNode p) { if (method == "account/login/completed") completed.TrySetResult(p); }
        codex.Notified += OnNote;
        string? loginId = null;
        try
        {
            var start = await codex.Request("account/login/start", new JsonObject { ["type"] = "chatgpt" }, 40, cancel);
            loginId = (string?)start?["loginId"];
            var url = (string?)start?["authUrl"] ?? "";
            // Nur die offizielle Anmeldeseite öffnen.
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https"
                || !(uri.Host is "openai.com" or "chatgpt.com" || uri.Host.EndsWith(".openai.com") || uri.Host.EndsWith(".chatgpt.com")))
                throw new BridgeException("Codex hat eine unerwartete Anmeldeseite geliefert. Die Anmeldung wurde abgebrochen.");
            openBrowser(url);
            var winner = await Task.WhenAny(completed.Task, codex.Exited).WaitAsync(TimeSpan.FromMinutes(10), cancel);
            if (winner != completed.Task) throw new BridgeException("Die Anmeldung wurde unterbrochen. Bitte noch einmal versuchen.");
            var result = await completed.Task;
            if ((bool?)result["success"] != true)
                throw new BridgeException("Die Anmeldung hat nicht geklappt. Bitte noch einmal versuchen.");
            loginId = null;
            return await ReadAccount(codex, cancel) ?? throw new BridgeException("Die Anmeldung hat nicht geklappt. Bitte noch einmal versuchen.");
        }
        catch (TimeoutException) { throw new BridgeException("Die Anmeldung hat zu lange gedauert. Bitte noch einmal versuchen."); }
        catch (CodexError e) { throw new BridgeException("Die Anmeldung konnte nicht gestartet werden: " + e.Message); }
        finally
        {
            codex.Notified -= OnNote;
            if (loginId is not null)
                try { await codex.Request("account/login/cancel", new JsonObject { ["loginId"] = loginId }, 5); }
                catch (Exception e) when (e is CodexError or BridgeException) { }
        }
    }
}
