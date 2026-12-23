using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BridgeOne;

/// <summary>Merkt sich, welches Codex-Gespräch zu welchem Projekt gehört. Bei leisem Zweifel gilt ein Name als neues Projekt.</summary>
static class Projects
{
    /// <summary>Id: Gespräch im Konto Account, "" = noch keins. Kept: Gespräche in anderen Konten, falls der Nutzer zurückwechselt.</summary>
    record Entry(string Name, string Id, string Account = "", Dictionary<string, string>? Kept = null);
    static string FilePath => Path.Combine(Paths.Data, "projects.json");

    /// <summary>Nur Groß- und Kleinschreibung und Leerzeichen sind egal. Alles andere unterscheidet Projekte.</summary>
    public static string Key(string name) => Clean(name).Normalize(NormalizationForm.FormC).ToLowerInvariant();

    public static string Clean(string name)
    {
        name = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return name.StartsWith("BridgeOne:", StringComparison.OrdinalIgnoreCase) ? name[10..].Trim() : name;
    }

    /// <summary>Konto und Gespräch eines Projekts. null: noch unbekannt.</summary>
    public static (string Account, string? Id)? Find(string project) =>
        Locked<(string, string?)?>(all => all.GetValueOrDefault(Key(project)) is { } e ? (e.Account, e.Id is { Length: > 0 } id ? id : null) : null);

    public static void Set(string project, string id, string account) => Locked(all =>
    {
        var known = all.GetValueOrDefault(Key(project));
        // Hat der Nutzer das Konto während des Auftrags gewechselt, gilt seine Wahl.
        return all[Key(project)] = known is null || known.Account == account ? new Entry(Clean(project), id, account, known?.Kept)
            : known with { Kept = new(known.Kept ?? []) { [account] = id } };
    }, save: true);

    public static List<(string Name, string Account)> All() => Locked(all => all.Values.Select(e => (e.Name, e.Account)).OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList());

    static Entry Move(Entry e, string account)
    {
        if (e.Account == account) return e;
        var kept = new Dictionary<string, string>(e.Kept ?? []);
        if (e.Id.Length > 0) kept[e.Account] = e.Id;
        kept.Remove(account, out var id);
        return e with { Account = account, Id = id ?? "", Kept = kept };
    }

    /// <summary>Das Projekt nutzt ab jetzt dieses Konto. Ein Gespräch gehört immer zu genau einem Konto und wandert nicht mit.</summary>
    public static void SetAccount(string project, string account) => Locked(all => all[Key(project)] = Move(all[Key(project)], account), save: true);

    /// <summary>Ein Konto wird entfernt: Seine Projekte wechseln zu einem anderen.</summary>
    public static void Drop(string account, string to) => Locked(all =>
    {
        foreach (var (key, e) in all.ToList())
        {
            var moved = e.Account == account ? Move(e, to) : e;
            moved.Kept?.Remove(account);
            all[key] = moved;
        }
        return 0;
    }, save: true);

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
