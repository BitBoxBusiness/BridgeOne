using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BridgeOne;

/// <summary>Eine Meldung, die so an den Nutzer oder an Claude gehen darf.</summary>
class BridgeException(string message) : Exception(message);

static class Paths
{
    // Absichtlich nicht in AppData: Startet die Store-Version von Claude ein Programm, leitet Windows
    // dessen AppData-Schreibzugriffe um. Fenster und Claude-Teil sähen dann verschiedene Dateien.
    public static string Data { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".bridgeone");
    public static string Settings => Path.Combine(Data, "settings.json");
    public static string Connected => Path.Combine(Data, "connected.json");
    public static string Limits => Path.Combine(Data, "limits.json");
    public static string Jobs => Path.Combine(Data, "jobs");
    public static string CodexFolder => Path.Combine(AppContext.BaseDirectory, "codex-" + CodexDownload.Version);
    public static string Codex => Path.Combine(CodexFolder, "bin", "codex.exe");
    public static string Exe => Path.Combine(AppContext.BaseDirectory, "BridgeOne.exe");

    public static string Images()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var dir = Path.Combine(string.IsNullOrEmpty(pictures) ? Data : pictures, "BridgeOne");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllText(temp, text);
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

/// <summary>Wird nur vom Fenster geschrieben; der Claude-Teil liest nur.</summary>
record Settings
{
    public const int HardLimit = 5;
    public bool Enabled { get; init; }
    public bool AllowAutomatic { get; init; } = true;
    public int MaxAutomatic { get; init; } = HardLimit;
    public bool AllowAsk { get; init; } = true;
    /// <summary>Bilddateien in Projektordner kopieren und Bilder vom PC an ChatGPT schicken.</summary>
    public bool AllowCopy { get; init; } = true;
    /// <summary>Gespräche in der ChatGPT-App öffnen und in ihrer Verlaufsleiste lassen.</summary>
    public bool ShowChats { get; init; } = true;
    public bool SetupDone { get; init; }

    /// <summary>Fehlt die Datei oder ist sie kaputt, gilt: ausgeschaltet.</summary>
    public static Settings Load()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Paths.Settings)) ?? new Settings();
                return s with { MaxAutomatic = Math.Clamp(s.MaxAutomatic, 0, HardLimit) };
            }
            catch (JsonException) { return new Settings(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (e is FileNotFoundException or DirectoryNotFoundException || attempt >= 3) return new Settings();
                Thread.Sleep(30);
            }
        }
    }

    public void Save() => Paths.WriteAtomic(Paths.Settings, JsonSerializer.Serialize(this));
}

/// <summary>
/// Zählt Bilder, die Claude ohne ausdrücklichen Wunsch des Nutzers holt.
/// Den Aufgabennamen nennt Claude selbst. Damit ein neuer Name die Grenze nicht aushebelt,
/// gilt sie zusätzlich für alle Aufgaben zusammen innerhalb von 30 Minuten.
/// </summary>
static class AutoLimit
{
    static readonly TimeSpan Window = TimeSpan.FromMinutes(30), Keep = TimeSpan.FromDays(7);
    record Entry(string Id, string Task, DateTimeOffset At);

    public static int Reserve(string id, string task, int max)
    {
        task = task.Trim().ToLowerInvariant();
        return Locked(list =>
        {
            var now = DateTimeOffset.UtcNow;
            var used = Math.Max(list.Count(e => e.Task == task), list.Count(e => now - e.At < Window));
            if (used >= max)
                throw new BridgeException(
                    $"Grenze erreicht: höchstens {max} automatische Bilder pro Aufgabe. Erstelle keine weiteren Bilder " +
                    "von dir aus. Frag den Nutzer, ob er noch eins möchte. Nur wenn er ausdrücklich zustimmt, rufe " +
                    "create_image mit requested_by=\"user\" auf.");
            list.Add(new Entry(id, task, now));
            return used + 1;
        });
    }

    /// <summary>Gibt den Platz frei, wenn sicher kein Bild entstanden ist.</summary>
    public static void Release(string id) => Locked(list => list.RemoveAll(e => e.Id == id));

    static T Locked<T>(Func<List<Entry>, T> work)
    {
        Directory.CreateDirectory(Paths.Data);
        for (var attempt = 0; ; attempt++)
        {
            FileStream file;
            try { file = new FileStream(Paths.Limits, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (attempt < 100) { Thread.Sleep(30); continue; }
            using (file)
            {
                List<Entry> list;
                try { list = file.Length == 0 ? [] : JsonSerializer.Deserialize<List<Entry>>(file) ?? []; }
                catch (JsonException) { throw new BridgeException("Der Bildzähler ist beschädigt. Bitte BridgeOne neu installieren."); }
                list.RemoveAll(e => DateTimeOffset.UtcNow - e.At > Keep);
                var result = work(list);
                file.SetLength(0);
                JsonSerializer.Serialize(file, list);
                return result;
            }
        }
    }
}
