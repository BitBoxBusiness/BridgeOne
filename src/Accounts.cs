using System.IO;
using System.Text.Json;

namespace BridgeOne;

/// <summary>Ein ChatGPT-Konto. Id "" ist das Hauptkonto: der normale Codex-Login dieses PCs, den auch die ChatGPT-App nutzt.</summary>
record Login(string Id, string Name, string Email = "", string Plan = "");

/// <summary>
/// Weitere ChatGPT-Konten, etwa privat und Arbeit. Jedes hat einen eigenen Codex-Ordner, in dem Codex selbst die Anmeldung verwaltet.
/// Welches Konto ein Projekt nutzt, legt nur der Nutzer im Fenster fest. BridgeOne wechselt nie von selbst, auch nicht bei leerem Kontingent.
/// Die Datei wird nur vom Fenster geschrieben; der Claude-Teil liest nur.
/// </summary>
record Accounts
{
    public string Default { get; init; } = "";
    public List<Login> Items { get; init; } = [];

    static string FilePath => Path.Combine(Paths.Data, "accounts.json");
    static string Folder => Path.Combine(Paths.Data, "accounts");

    public static Accounts Load()
    {
        for (var attempt = 0; ; attempt++)
            try
            {
                var a = File.Exists(FilePath) ? JsonSerializer.Deserialize<Accounts>(File.ReadAllText(FilePath)) ?? new() : new();
                if (a.Items.All(i => i.Id != "")) a = a with { Items = [new Login("", "Hauptkonto"), .. a.Items] };
                return a.Items.Any(i => i.Id == a.Default) ? a : a with { Default = "" };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 5) { Thread.Sleep(30); }
            // Nie raten: Sonst ginge ein Auftrag über das falsche Konto.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            { throw new BridgeException("BridgeOne kann die Liste der ChatGPT-Konten nicht lesen: " + e.Message); }
    }

    public void Save() => Paths.WriteAtomic(FilePath, JsonSerializer.Serialize(this));

    public Login? Find(string id) => Items.FirstOrDefault(i => i.Id == id);

    public Accounts With(Login login) => this with { Items = Find(login.Id) is null ? [.. Items, login] : [.. Items.Select(i => i.Id == login.Id ? login : i)] };

    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    static bool IsId(string id) => id.Length == 12 && id.All(char.IsAsciiHexDigitLower);

    /// <summary>Der Codex-Ordner eines weiteren Kontos. null beim Hauptkonto.</summary>
    public static string? Home(string id) => id == "" ? null
        : IsId(id) ? Path.Combine(Folder, id) : throw new BridgeException("Dieses ChatGPT-Konto kennt BridgeOne nicht.");

    /// <summary>Löscht den Codex-Ordner eines weiteren Kontos samt Anmeldung und Gesprächen. Das Hauptkonto bleibt immer unberührt.</summary>
    public static void DeleteHome(string id)
    {
        if (Home(id) is { } home && Directory.Exists(home)) Directory.Delete(home, recursive: true);
    }
}
