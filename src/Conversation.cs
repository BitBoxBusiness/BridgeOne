using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BridgeOne;

record TurnResult(string ConversationId, JsonObject? Image, string Text, JsonNode? Error);

/// <summary>Führt eine Runde in einer Codex-Unterhaltung aus. Sie bleibt in der ChatGPT-/Codex-App sichtbar.</summary>
static class Conversation
{
    static readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();
    static string KnownFile(string id) => Path.Combine(Paths.Data, "conversations", id);

    /// <summary>Claude darf nur Unterhaltungen fortsetzen, die BridgeOne selbst begonnen hat, keine fremden.</summary>
    public static void EnsureOwn(string id)
    {
        if (!Guid.TryParseExact(id, "D", out _) || !File.Exists(KnownFile(id)))
            throw new BridgeException("Diese conversation_id gehört zu keiner BridgeOne-Unterhaltung. Lass sie weg, um eine neue zu beginnen.");
    }

    public static async Task<TurnResult> Run(string? existing, string title, string rules, string message, IReadOnlyList<string> images,
        bool drawing, Action? onDrawing, CancellationToken cancel)
    {
        var gate = existing is null ? null : locks.GetOrAdd(existing, _ => new SemaphoreSlim(1, 1));
        if (gate is not null) await gate.WaitAsync(cancel);
        try { return await RunTurn(existing, title, rules, message, images, drawing, onDrawing, cancel); }
        finally { gate?.Release(); }
    }

    static async Task<TurnResult> RunTurn(string? existing, string title, string rules, string message, IReadOnlyList<string> images,
        bool drawing, Action? onDrawing, CancellationToken cancel)
    {
        await using var codex = await CodexClient.StartAsync(drawing, cancel);
        var account = await ChatGpt.ReadAccount(codex, cancel) ?? throw new BridgeException(ChatGpt.NotLoggedIn);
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
        if (existing is not null) { threadParams["threadId"] = existing; threadParams["excludeTurns"] = true; }
        JsonNode? thread;
        try { thread = await codex.Request(existing is null ? "thread/start" : "thread/resume", threadParams, 60, cancel); }
        catch (CodexError) when (existing is not null)
        { throw new BridgeException("Diese Unterhaltung lässt sich nicht fortsetzen, vermutlich wurde sie gelöscht. Beginne eine neue ohne conversation_id."); }
        var id = (string?)thread?["thread"]?["id"] ?? throw new BridgeException("Codex konnte keine Unterhaltung starten.");
        if (existing is null)
        {
            await codex.Request("thread/name/set", new JsonObject { ["threadId"] = id, ["name"] = "BridgeOne: " + title }, 20, cancel);
            Paths.WriteAtomic(KnownFile(id), "");
        }

        var input = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = message });
        foreach (var path in images) input.Add(new JsonObject { ["type"] = "localImage", ["path"] = path });
        var turn = await codex.Request("turn/start", new JsonObject { ["threadId"] = id, ["input"] = input }, 60, cancel);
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

    /// <summary>Macht aus einem Fehlschlag einen verständlichen Satz.</summary>
    public static BridgeException Explain(TurnResult r, string what)
    {
        var limit = (string?)r.Image?["failure"]?["type"] == "usageLimitExceeded"
            || (r.Error is JsonObject o && o["codexErrorInfo"] is JsonValue v && v.TryGetValue<string>(out var code) && code == "usageLimitExceeded");
        if (limit) return new("Das Kontingent deines ChatGPT-Abos ist gerade aufgebraucht. Bitte später noch einmal versuchen.");
        if (r.Error is JsonObject e && (string?)e["message"] is { Length: > 0 } message) return new("ChatGPT hat einen Fehler gemeldet: " + message);
        return new(what + (r.Text.Length > 0 ? " Antwort von ChatGPT: " + r.Text : ""));
    }
}
