using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BridgeOne;

/// <summary>Trägt BridgeOne in die Claude-Desktop-App ein. Fasst ausschließlich den Eintrag "bridgeone" an.</summary>
static class ClaudeApp
{
    const string Key = "bridgeone", FileName = "claude_desktop_config.json";
    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string ClassicExe => Path.Combine(Local, "AnthropicClaude", "claude.exe");

    /// <summary>Ordner der Store-Version (MSIX), falls vorhanden.</summary>
    static string? Package
    {
        get
        {
            var packages = Path.Combine(Local, "Packages");
            return Directory.Exists(packages) ? Directory.GetDirectories(packages, "Claude_*").FirstOrDefault() : null;
        }
    }

    /// <summary>Datenordner neuerer Store-Versionen. Gibt es dort eine Einstellungsdatei, liest Claude nur noch diese.</summary>
    static string? NewData
    {
        get
        {
            var dir = Package is { } p ? Path.Combine(Local, "Claude-Data", Path.GetFileName(p).ToLowerInvariant()) : null;
            return Directory.Exists(dir) ? dir : null;
        }
    }

    public static bool IsInstalled => Package is not null || File.Exists(ClassicExe);

    static List<string> ConfigFiles(bool create)
    {
        var classic = Path.Combine(Roaming, "Claude", FileName);
        var packaged = Package is { } p ? Path.Combine(p, "LocalCache", "Roaming", "Claude", FileName) : null;
        var current = NewData is { } d ? Path.Combine(d, FileName) : null;
        var all = new[] { current, classic, packaged }.OfType<string>().ToList();
        var existing = all.Where(File.Exists).ToList();
        // Gibt es nur die normale Datei, darf keine zweite im Store-Ordner entstehen:
        // Sie würde die erste verdecken, und alle anderen Verbindungen wären für Claude weg.
        return existing.Count > 0 || !create ? existing : all;
    }

    public static bool IsConnected
    {
        get
        {
            try
            {
                var files = ConfigFiles(create: false);
                return files.Count > 0 && files.All(f => Read(f)["mcpServers"]?[Key]?["command"] is JsonValue v
                    && v.TryGetValue<string>(out var c) && c.Equals(Paths.Exe, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception e) when (e is BridgeException or IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
        }
    }

    public static void Connect() => Edit(ConfigFiles(create: true), servers => servers[Key] = new JsonObject
    {
        ["command"] = Paths.Exe, ["args"] = new JsonArray("--mcp"),
    });

    public static void Disconnect() => Edit(ConfigFiles(create: false), servers => servers.Remove(Key));

    static JsonObject Read(string file)
    {
        var text = File.Exists(file) ? File.ReadAllText(file) : "";
        if (string.IsNullOrWhiteSpace(text)) return [];
        try
        {
            var root = JsonNode.Parse(text) as JsonObject ?? throw new JsonException();
            _ = root.Count; // deckt doppelte Schlüssel auf
            if (root["mcpServers"] is not (null or JsonObject)) throw new JsonException();
            return root;
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        { throw new BridgeException("Die Einstellungsdatei von Claude ist beschädigt. BridgeOne hat nichts daran geändert:\n" + file); }
    }

    static void Edit(List<string> files, Action<JsonObject> change)
    {
        var plans = new List<(string File, string Text)>();
        foreach (var file in files) // erst alles prüfen, dann schreiben
        {
            var root = Read(file);
            var before = (JsonObject)root.DeepClone();
            if (root["mcpServers"] is not JsonObject servers)
            {
                servers = [];
                change(servers);
                if (servers.Count == 0) continue;
                root["mcpServers"] = servers;
            }
            else change(servers);
            var text = root.ToJsonString(Pretty);
            if (!SameExceptOwn(before, (JsonObject)JsonNode.Parse(text)!))
                throw new BridgeException("Sicherheitsprüfung fehlgeschlagen. Die Einstellungen von Claude wurden nicht geändert.");
            if (!JsonNode.DeepEquals(before, root)) plans.Add((file, text));
        }
        foreach (var (file, text) in plans) Paths.WriteAtomic(file, text);
    }

    static bool SameExceptOwn(JsonObject a, JsonObject b)
    {
        static JsonObject Strip(JsonObject o)
        {
            var c = (JsonObject)o.DeepClone();
            if (c["mcpServers"] is JsonObject s) { s.Remove(Key); if (s.Count == 0) c.Remove("mcpServers"); }
            return c;
        }
        return JsonNode.DeepEquals(Strip(a), Strip(b));
    }

    /// <summary>Nur die Desktop-App, nicht das gleichnamige Kommandozeilenprogramm Claude Code.</summary>
    static List<Process> Running()
    {
        var found = new List<Process>();
        foreach (var p in Process.GetProcessesByName("claude"))
        {
            string path;
            try { path = p.MainModule?.FileName ?? ""; }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { path = ""; }
            if (path.Contains(@"\AnthropicClaude\", StringComparison.OrdinalIgnoreCase)
                || path.Contains(@"\WindowsApps\Claude_", StringComparison.OrdinalIgnoreCase)) found.Add(p);
            else p.Dispose();
        }
        return found;
    }

    public static bool IsRunning { get { var r = Running(); r.ForEach(p => p.Dispose()); return r.Count > 0; } }

    public static async Task Stop()
    {
        for (var i = 0; i < 20; i++)
        {
            var running = Running();
            if (running.Count == 0) return;
            foreach (var p in running)
                using (p)
                    try { p.Kill(entireProcessTree: true); }
                    catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or AggregateException) { }
            await Task.Delay(500);
        }
        throw new BridgeException("Claude ließ sich nicht schließen. Beende Claude bitte selbst und versuche es noch einmal.");
    }

    public static void Start()
    {
        try
        {
            if (Package is { } p) Process.Start(new ProcessStartInfo("explorer.exe", $@"shell:AppsFolder\{Path.GetFileName(p)}!Claude") { UseShellExecute = true })?.Dispose();
            else Process.Start(new ProcessStartInfo(ClassicExe) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception) { throw new BridgeException("Claude konnte nicht automatisch geöffnet werden. Bitte öffne Claude selbst."); }
    }

    /// <summary>Wann sich Claude zuletzt wirklich bei BridgeOne gemeldet hat.</summary>
    public static DateTimeOffset? LastSeen
    {
        get
        {
            try { return DateTimeOffset.Parse((string)JsonNode.Parse(File.ReadAllText(Paths.Connected))!["at"]!); }
            catch (Exception e) when (e is IOException or JsonException or FormatException or NullReferenceException or ArgumentNullException or UnauthorizedAccessException) { return null; }
        }
    }
}
