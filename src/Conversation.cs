using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BridgeOne;

record TurnResult(string ConversationId, JsonObject? Image, string Text, JsonNode? Error, bool Fresh = false, bool Lost = false, bool Copied = false);

/// <summary>Was BridgeOne zu einem eigenen Gespräch weiß. Hidden: BridgeOne hat es archiviert, nicht der Nutzer.
/// Account: das ChatGPT-Konto, zu dem es gehört. Next: Es geht in dieser Kopie weiter. LastTurn: letzte Runde vor der Kopie, solange das Original noch nicht aufgeräumt ist.</summary>
record Known(string? Project = null, bool Hidden = false, string? Next = null, string? LastTurn = null, string Account = "");

/// <summary>Führt eine Runde in einer Codex-Unterhaltung aus. Sie bleibt in der ChatGPT-/Codex-App sichtbar.</summary>
static class Conversation
{
    static string KnownFile(string id) => Path.Combine(Paths.Data, "conversations", id);

    static Known ReadKnown(string id)
    {
        try { return File.ReadAllText(KnownFile(id)) is { Length: > 0 } text ? JsonSerializer.Deserialize<Known>(text) ?? new() : new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    static void WriteKnown(string id, Known known) => Paths.WriteAtomic(KnownFile(id), JsonSerializer.Serialize(known));

    /// <summary>Merkt am Zeitstempel, auch für andere BridgeOne-Prozesse, dass in diesem Gespräch gerade etwas passiert.</summary>
    static DateTime Touch(string id)
    {
        try { File.SetLastWriteTimeUtc(KnownFile(id), DateTime.UtcNow); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return File.GetLastWriteTimeUtc(KnownFile(id));
    }

    /// <summary>Claude darf nur Unterhaltungen fortsetzen, die BridgeOne selbst begonnen hat, keine fremden.</summary>
    public static void EnsureOwn(string id)
    {
        if (!Guid.TryParseExact(id, "D", out _) || !File.Exists(KnownFile(id)))
            throw new BridgeException("Diese conversation_id gehört zu keiner BridgeOne-Unterhaltung. Lass sie weg, um eine neue zu beginnen.");
    }

    /// <summary>Ein Projekt hat genau ein Gespräch. Ohne Projekt zählt die conversation_id, sonst beginnt ein neues.</summary>
    public static async Task<TurnResult> Run(Order order, string rules, string message, Action? onDrawing, CancellationToken cancel)
    {
        using var project = order.Project is null ? null : await Gate.Enter("projekt " + Projects.Key(order.Project), cancel);
        // Das Konto steht fest: beim Projekt, sonst beim Gespräch. Nur Neues beginnt im Standardkonto.
        var accounts = Accounts.Load();
        var (account, existing) = order.Project is null
            ? (order.ConversationId is { } given ? ReadKnown(given).Account : accounts.Default, order.ConversationId)
            : Projects.Find(order.Project) ?? (accounts.Default, null);
        if (accounts.Find(account) is null)
            throw new BridgeException("Das ChatGPT-Konto dieses Gesprächs gibt es in BridgeOne nicht mehr. Der Nutzer kann in BridgeOne unter Projekte ein anderes wählen.");
        // Eine ältere conversation_id führt zur neuesten Kopie desselben Gesprächs.
        for (var hops = 0; existing is not null && hops < 1000 && ReadKnown(existing).Next is { } next; hops++) existing = next;
        using var conversation = existing is null ? null : await Gate.Enter("gespräch " + existing, cancel);
        if (existing is not null) Touch(existing);
        var turn = await RunTurn(existing, account, order, rules, message, onDrawing, cancel);
        // Erst jetzt ist alles gespeichert, und die App zeigt Frage, Antwort und Bild zusammen. Claude wartet nicht darauf.
        // Kommt gleich der nächste Auftrag, öffnet erst dieser: Ein offenes Gespräch ist gesperrt, und jeder weitere Auftrag bräuchte eine Kopie.
        var stamp = Touch(turn.ConversationId);
        // Gespräche weiterer Konten kennt die App nicht: Sie ist im Hauptkonto angemeldet.
        if (account == "" && Settings.Load().ShowChats)
            _ = Task.Run(() => ChatGptApp.Show(turn.ConversationId, () => File.GetLastWriteTimeUtc(KnownFile(turn.ConversationId)) == stamp), CancellationToken.None);
        return turn;
    }

    /// <summary>Setzt ein Gespräch fort. null: Der Nutzer hat es gelöscht oder selbst archiviert.</summary>
    static async Task<JsonNode?> Resume(CodexClient codex, string id, JsonObject parameters, CancellationToken cancel)
    {
        parameters = (JsonObject)parameters.DeepClone();
        parameters["threadId"] = id;
        parameters["excludeTurns"] = true;
        for (var second = false; ; second = true)
            try { return await codex.Request("thread/resume", parameters.DeepClone(), 60, cancel); }
            catch (CodexError e) when (!second && e.Message.Contains("is archived"))
            {
                if (!ReadKnown(id).Hidden) return null;
                try { await codex.Request("thread/unarchive", new JsonObject { ["threadId"] = id }, 20, cancel); }
                catch (CodexError) { return null; }
            }
            catch (CodexError e) when (e.Message.Contains("no rollout") || e.Message.Contains("not found")) { return null; }
    }

    static JsonArray Input(Order order, string message)
    {
        var input = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = message, ["text_elements"] = new JsonArray() });
        foreach (var path in order.Images) input.Add(new JsonObject { ["type"] = "localImage", ["path"] = path });
        return input;
    }

    static bool IsBusy(CodexError e) => e.Message.Contains("active writer");

    /// <summary>
    /// Hat die ChatGPT-App das Gespräch offen, darf nur sie hineinschreiben. Dort hätte ChatGPT aber auch die Werkzeuge der App
    /// (verbundene Dienste, Browser- und PC-Steuerung). Deshalb geht es in einer Kopie mit dem ganzen Verlauf weiter, die BridgeOne selbst führt.
    /// </summary>
    static async Task<JsonNode?> Copy(CodexClient codex, string id, JsonObject parameters, CancellationToken cancel)
    {
        parameters = (JsonObject)parameters.DeepClone();
        parameters["threadId"] = id;
        parameters["excludeTurns"] = true;
        return await codex.Request("thread/fork", parameters, 60, cancel);
    }

    static async Task<string?> LastTurn(CodexClient codex, string id) => (string?)(await codex.Request("thread/turns/list",
        new JsonObject { ["threadId"] = id, ["limit"] = 1, ["sortDirection"] = "desc" }, 20))?["data"]?.AsArray().FirstOrDefault()?["id"];

    /// <summary>
    /// Räumt Gespräche, die durch eine Kopie ersetzt sind, ins Codex-Archiv, sobald die App sie freigibt.
    /// Hat der Nutzer dort inzwischen selbst weitergeschrieben, bleiben sie stehen.
    /// </summary>
    static async Task ArchiveReplaced(CodexClient codex, string account)
    {
        foreach (var file in new DirectoryInfo(Path.Combine(Paths.Data, "conversations")).GetFiles().Where(f => f.Length > 0))
        {
            var known = ReadKnown(file.Name);
            if (known is not { Next: not null, LastTurn: { } last } || known.Account != account) continue;
            try
            {
                if (await LastTurn(codex, file.Name) == last) await codex.Request("thread/archive", new JsonObject { ["threadId"] = file.Name }, 15);
            }
            catch (CodexError e) when (IsBusy(e)) { continue; } // noch offen, beim nächsten Auftrag wieder
            catch (CodexError) { } // vom Nutzer gelöscht oder schon archiviert
            WriteKnown(file.Name, known with { LastTurn = null });
        }
    }

    static async Task<TurnResult> RunTurn(string? existing, string login, Order order, string rules, string message, Action? onDrawing, CancellationToken cancel)
    {
        await using var codex = await CodexClient.StartAsync(order.Drawing, login, cancel);
        var account = await ChatGpt.ReadAccount(codex, cancel) ?? throw new BridgeException(ChatGpt.NotLoggedIn(login));
        await ChatGpt.EnsureNoExtraCost(codex, account, cancel);

        var sync = new object();
        JsonObject? image = null;
        string text = "", final = "";
        var started = 0;
        var secondImage = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        codex.Notified += (method, p) =>
        {
            lock (sync)
            {
                var item = p["item"];
                var type = (string?)item?["type"];
                if (method == "item/started" && type == "imageGeneration")
                {
                    onDrawing?.Invoke();
                    if (++started > 1) secondImage.TrySetResult();
                }
                else if (method == "item/completed" && type == "imageGeneration") image ??= item as JsonObject;
                else if (method == "item/completed" && type == "agentMessage" && (string?)item!["text"] is { Length: > 0 } part)
                {
                    text = part;
                    if ((string?)item["phase"] is "final_answer" or "partial_answer") final += (final.Length > 0 ? "\n\n" : "") + part;
                }
                else if (method == "turn/completed") finished.TrySetResult(p["turn"] ?? new JsonObject());
            }
        };

        // Eigene Zusatzprogramme (MCP) aus der Codex-Einrichtung des Nutzers bleiben hier außen vor. Gilt nur für diese Unterhaltung.
        var servers = new JsonObject();
        var config = await codex.Request("config/read", new JsonObject { ["includeLayers"] = false }, 30, cancel);
        if (config?["config"]?["mcp_servers"] is JsonObject configured)
            foreach (var (name, _) in configured) servers[name] = new JsonObject { ["enabled"] = false };

        var threadParams = new JsonObject
        {
            ["cwd"] = Paths.Images(), ["sandbox"] = "read-only", ["approvalPolicy"] = "never", ["modelProvider"] = "openai",
            ["developerInstructions"] = rules, ["config"] = new JsonObject { ["web_search"] = "live", ["mcp_servers"] = servers },
        };
        JsonNode? thread = null;
        var copied = false;
        if (existing is not null)
            try { thread = await Resume(codex, existing, threadParams, cancel); }
            catch (CodexError e) when (IsBusy(e)) { thread = await Copy(codex, existing, threadParams, cancel); copied = true; }
        var fresh = thread is null;
        thread ??= await codex.Request("thread/start", threadParams, 60, cancel);
        var id = (string?)thread?["thread"]?["id"] ?? throw new BridgeException("Codex konnte keine Unterhaltung starten.");
        var known = fresh || copied ? new Known(order.Project, Account: login) : ReadKnown(id);
        if (fresh || copied)
        {
            var name = copied && (string?)thread?["thread"]?["name"] is { Length: > 0 } same ? same : "BridgeOne: " + (order.Project ?? order.Title);
            await codex.Request("thread/name/set", new JsonObject { ["threadId"] = id, ["name"] = name }, 20, cancel);
            WriteKnown(id, known);
            if (order.Project is not null) Projects.Set(order.Project, id, login);
            if (copied) await Replace(name);
        }
        try { return await Turn() with { Fresh = fresh, Lost = fresh && existing is not null, Copied = copied }; }
        finally { await Tidy(); }

        // Das alte Gespräch bleibt lesbar, heißt aber anders, damit in der Verlaufsleiste klar ist, wo es weitergeht.
        async Task Replace(string name)
        {
            string? last = null;
            try
            {
                last = await LastTurn(codex, existing!);
                await codex.Request("thread/name/set", new JsonObject { ["threadId"] = existing, ["name"] = name + " (früher)" }, 20);
            }
            catch (Exception e) when (e is CodexError or BridgeException) { }
            WriteKnown(existing!, ReadKnown(existing!) with { Next = id, LastTurn = last });
        }

        // Schalter "Chats in ChatGPT anzeigen" aus: Neue Gespräche verschwinden über Codex' offizielles Archiv aus der Verlaufsleiste.
        async Task Tidy()
        {
            var hide = !Settings.Load().ShowChats && (fresh || known.Hidden);
            if (hide)
                try { await codex.Request("thread/archive", new JsonObject { ["threadId"] = id }, 15); }
                catch (Exception e) when (e is CodexError or BridgeException) { }
            if (hide != known.Hidden) WriteKnown(id, known with { Hidden = hide });
            try { await ArchiveReplaced(codex, login); }
            catch (Exception e) when (e is CodexError or BridgeException or IOException or UnauthorizedAccessException) { }
        }

        async Task<TurnResult> Turn()
        {
            var turn = await codex.Request("turn/start", new JsonObject { ["threadId"] = id, ["input"] = Input(order, message) }, 60, cancel);
            var turnId = (string?)turn?["turn"]?["id"];

            async Task Interrupt()
            {
                try
                {
                    await codex.Request("turn/interrupt", new JsonObject { ["threadId"] = id, ["turnId"] = turnId }, 5);
                    await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch (Exception e) when (e is CodexError or BridgeException or TimeoutException) { }
            }

            Task first;
            try { first = await Task.WhenAny(finished.Task, secondImage.Task, codex.Exited).WaitAsync(cancel); }
            catch (OperationCanceledException) { await Interrupt(); throw; }
            if (first == secondImage.Task) await Interrupt();
            lock (sync)
            {
                var error = finished.Task.IsCompletedSuccessfully ? finished.Task.Result["error"] : JsonValue.Create("abgebrochen");
                return new TurnResult(id, image, final.Length > 0 ? final : text, error);
            }
        }
    }

    /// <summary>Macht aus einem Fehlschlag einen verständlichen Satz.</summary>
    public static BridgeException Explain(TurnResult r, string what)
    {
        var limit = (string?)r.Image?["failure"]?["type"] == "usageLimitExceeded"
            || (r.Error is JsonObject o && o["codexErrorInfo"] is JsonValue v && v.TryGetValue<string>(out var code) && code == "usageLimitExceeded");
        if (limit) return new("Das Kontingent deines ChatGPT-Abos ist gerade aufgebraucht." + ChatGpt.WithoutChatGpt);
        if (r.Error is JsonObject e && (string?)e["message"] is { Length: > 0 } message) return new("ChatGPT hat einen Fehler gemeldet: " + message);
        return new(what + (r.Text.Length > 0 ? " Antwort von ChatGPT: " + r.Text : ""));
    }
}
