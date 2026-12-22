using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BridgeOne;

/// <summary>Merkt sich, welches Codex-Gespräch zu welchem Projekt gehört. Bei leisem Zweifel gilt ein Name als neues Projekt.</summary>
static class Projects
{
    record Entry(string Name, string Id);
    static string FilePath => Path.Combine(Paths.Data, "projects.json");

    /// <summary>Nur Groß- und Kleinschreibung und Leerzeichen sind egal. Alles andere unterscheidet Projekte.</summary>
    public static string Key(string name) => Clean(name).Normalize(NormalizationForm.FormC).ToLowerInvariant();

    public static string Clean(string name)
    {
        name = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return name.StartsWith("BridgeOne:", StringComparison.OrdinalIgnoreCase) ? name[10..].Trim() : name;
    }

    public static string? Find(string project) => Locked(all => all.GetValueOrDefault(Key(project))?.Id);
    public static void Set(string project, string id) => Locked(all => all[Key(project)] = new Entry(Clean(project), id), save: true);
    public static List<string> Others(string project) => Locked(all => all.Where(e => e.Key != Key(project)).Select(e => e.Value.Name).TakeLast(15).ToList());

    static T Locked<T>(Func<Dictionary<string, Entry>, T> work, bool save = false)
    {
        Directory.CreateDirectory(Paths.Data);
        for (var attempt = 0; ; attempt++)
        {
            FileStream file;
            try { file = new FileStream(FilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (attempt < 100) { Thread.Sleep(30); continue; }
            using (file)
            {
                Dictionary<string, Entry> all;
                try { all = file.Length == 0 ? [] : JsonSerializer.Deserialize<Dictionary<string, Entry>>(file) ?? []; }
                catch (JsonException) { all = []; } // Zuordnung unlesbar: lieber neue Gespräche als vermischte
                var result = work(all);
                if (save)
                {
                    file.SetLength(0);
                    JsonSerializer.Serialize(file, all);
                }
                return result;
            }
        }
    }
}

/// <summary>Lässt pro Projekt und pro Gespräch nur einen Auftrag gleichzeitig zu, auch über mehrere BridgeOne-Prozesse hinweg.</summary>
static class Gate
{
    public static async Task<IDisposable> Enter(string name, CancellationToken cancel)
    {
        var folder = Path.Combine(Paths.Data, "locks");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..32]);
        while (true)
        {
            // Windows gibt die Datei auch dann frei, wenn ein Prozess abstürzt.
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(200, cancel); }
        }
    }
}
