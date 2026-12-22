using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BridgeOne;

/// <summary>Ein Auftrag an ChatGPT. Drawing = Bild, sonst Textantwort.</summary>
record Order(bool Drawing, string Message, string Title, bool Automatic, string Task, string Aspect, bool Transparent,
    string? CopyTo, string? ConversationId, IReadOnlyList<string> Images, string? Project = null);

/// <summary>Ergebnis eines Auftrags: entweder eine Bilddatei (Path) oder ein Text (Answer).</summary>
record Result(string Id, string Title, string ConversationId, string? Path, string? CopyPath, string? Note, string? Answer,
    string? Project = null, string? Hint = null);

sealed class Job(string id, Order order)
{
    public string Id { get; } = id;
    public Order Order { get; } = order;
    public CancellationTokenSource Cancel { get; } = new();
    public Task<Result> Work { get; set; } = null!;
    public int AutomaticUsed { get; set; }
}

static class Jobs
{
    static readonly ConcurrentDictionary<string, Job> jobs = new();
    static readonly SemaphoreSlim slots = new(2);
    static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(15);

    // Ein Regelwerk für beides: Codex behält beim Fortsetzen die Regeln vom Anfang der Unterhaltung.
    const string DrawMark = "Bildauftrag: ";
    const string Rules =
        "Die Nachrichten kommen von Claude, einem anderen KI-Assistenten, der dich über BridgeOne für seinen Nutzer anspricht. " +
        "Beginnt eine Nachricht mit \"" + DrawMark + "\", dann erstelle mit dem eingebauten Bildwerkzeug genau EIN Bild. Sind Bilder angehängt " +
        "oder geht es um ein früheres Bild dieser Unterhaltung, dann nutze sie als Vorlage. Frage nicht nach und wiederhole die Erstellung nie. " +
        "Antworte danach mit einem kurzen Satz auf Deutsch. Kannst du das Bild nicht erstellen, nenne kurz den Grund. " +
        "Bei allen anderen Nachrichten erstelle kein Bild, sondern antworte vollständig und direkt in der Sprache der Nachricht. Sag offen, wenn du " +
        "anderer Meinung oder unsicher bist, und nutze die Websuche, wenn aktuelle Informationen nötig sind. " +
        "Du hast keinen Zugriff auf Dateien und führst keine Befehle aus.";

    public static Job Start(Order order)
    {
        var settings = Settings.Load();
        EnsureOn(settings);
        if (order.CopyTo is not null) CheckCopyFolder(order.CopyTo, settings);
        if (order.Images.Count > 0) CheckAttachments(order.Images, settings);
        if (order is { Project: null, ConversationId: { } conversation }) Conversation.EnsureOwn(conversation);
        var job = new Job("job-" + Guid.NewGuid().ToString("N")[..10], order);
        if (order.Automatic && !order.Drawing && !settings.AllowAsk)
            throw new BridgeException("Der Nutzer hat nicht erlaubt, dass du ChatGPT von dir aus fragst. Frag ihn, ob du das darfst. " +
                "Nur wenn er ausdrücklich zustimmt, rufe ask_chatgpt mit requested_by=\"user\" auf.");
        if (order.Automatic && order.Drawing)
        {
            if (!settings.AllowAutomatic || settings.MaxAutomatic == 0)
                throw new BridgeException("Der Nutzer hat automatische Bilder in BridgeOne nicht erlaubt. Frag ihn, ob er ein Bild möchte. " +
                    "Nur wenn er ausdrücklich zustimmt, rufe create_image mit requested_by=\"user\" auf.");
            job.AutomaticUsed = AutoLimit.Reserve(job.Id, order.Task, settings.MaxAutomatic);
        }
        jobs[job.Id] = job;
        job.Work = Task.Run(() => Run(job));
        return job;
    }

    public static Job? Find(string id) => jobs.GetValueOrDefault(id);

    public static Result? FindFinished(string id)
    {
        if (!id.StartsWith("job-") || !id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return null;
        try { return JsonSerializer.Deserialize<Result>(File.ReadAllText(Path.Combine(Paths.Jobs, id + ".json"))); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public static void CancelAll() { foreach (var j in jobs.Values) j.Cancel.Cancel(); }

    public static void EnsureOn(Settings s)
    {
        if (!s.SetupDone) throw new BridgeException("BridgeOne ist noch nicht fertig eingerichtet. Der Nutzer muss BridgeOne einmal öffnen und die Einrichtung abschließen.");
        if (!s.Enabled) throw new BridgeException("BridgeOne ist ausgeschaltet. Der Nutzer kann es im BridgeOne-Fenster mit dem Schalter einschalten.");
    }

    static async Task<Result> Run(Job job)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(job.Cancel.Token);
        stop.CancelAfter(MaxDuration);
        var switchedOff = false;
        using var watch = new Timer(_ =>
        {
            if (Settings.Load().Enabled) return;
            switchedOff = true;
            try { stop.Cancel(); } catch (ObjectDisposedException) { }
        }, null, 1000, 1000);
        // Ab dem Moment, in dem ChatGPT zu zeichnen beginnt, zählt das Bild, auch wenn danach etwas schiefgeht.
        var drawing = false;
        try
        {
            await slots.WaitAsync(stop.Token);
            try
            {
                var o = job.Order;
                var turn = await Conversation.Run(o, Rules, o.Drawing ? DrawMessage(o) : o.Message, () => drawing = true, stop.Token);
                if (o.Drawing)
                    return turn.Image is null || (string?)turn.Image["status"] == "failed"
                        ? throw Conversation.Explain(turn, "ChatGPT hat kein Bild erstellt.") : Store(job, turn);
                return turn.Error is not null || turn.Text.Length == 0
                    ? throw Conversation.Explain(turn, "ChatGPT hat nicht vollständig geantwortet.")
                    : new Result(job.Id, o.Title, turn.ConversationId, null, null, null, turn.Text, o.Project, Hint(o, turn));
            }
            finally { slots.Release(); }
        }
        catch (OperationCanceledException)
        {
            throw new BridgeException(switchedOff ? "BridgeOne wurde ausgeschaltet. Der Auftrag wurde abgebrochen."
                : job.Cancel.IsCancellationRequested ? "Der Auftrag wurde abgebrochen."
                : "ChatGPT ist nach 15 Minuten nicht fertig geworden. Der Auftrag wurde abgebrochen.");
        }
        catch (CodexError e) { throw new BridgeException("ChatGPT hat einen Fehler gemeldet: " + e.Message); }
        finally { if (job.Order is { Automatic: true, Drawing: true } && !drawing) AutoLimit.Release(job.Id); }
    }

    /// <summary>Sagt Claude, wenn ein neues Gespräch begonnen hat. ChatGPT kennt dann nichts von früher.</summary>
    static string? Hint(Order o, TurnResult turn)
    {
        if (turn.Copied)
            return "Das Gespräch war in der ChatGPT-App offen. Damit ChatGPT dort nicht die Werkzeuge der App benutzen kann, ging es in einer Kopie mit dem " +
                "ganzen Verlauf weiter. Das alte heißt jetzt \"(früher)\" und wird später archiviert. Sag das dem Nutzer einmal kurz, nicht bei jedem Auftrag.";
        if (!turn.Fresh) return null;
        var hint = turn.Lost ? "Das frühere Gespräch gibt es in ChatGPT nicht mehr, deshalb hat ein neues begonnen. ChatGPT kennt darin nichts von früher." : "";
        if (o.Project is null) return hint.Length > 0 ? hint : null;
        if (!turn.Lost) hint = $"Für das Projekt \"{o.Project}\" hat ein neues Gespräch begonnen.";
        var others = Projects.Others(o.Project);
        return others.Count == 0 || turn.Lost ? hint : hint + " Andere Projekte mit Gespräch: " + string.Join(", ", others.Select(n => $"\"{n}\"")) +
            ". War eins davon gemeint, nutze beim nächsten Mal genau diesen Namen.";
    }

    static string DrawMessage(Order o) => DrawMark + o.Message + o.Aspect switch
    {
        "landscape" => "\n\nFormat: Querformat (3:2)", "portrait" => "\n\nFormat: Hochformat (2:3)",
        "square" => "\n\nFormat: Quadrat (1:1)", _ => "",
    } + (o.Transparent ? "\nHintergrund: transparent" : "");

    static void CheckAttachments(IReadOnlyList<string> images, Settings settings)
    {
        if (!settings.AllowCopy) throw new BridgeException("Der Nutzer hat den Austausch von Bilddateien nicht erlaubt. Lass image_paths weg.");
        if (images.Count > 5) throw new BridgeException("Höchstens 5 Bilder pro Nachricht.");
        foreach (var path in images)
        {
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || path.StartsWith("//") || !File.Exists(path))
                throw new BridgeException("Diese Bilddatei gibt es nicht (voller Pfad nötig): " + path);
            if (new FileInfo(path).Length > 20_000_000) throw new BridgeException("Diese Bilddatei ist größer als 20 MB: " + path);
            // Am Inhalt prüfen, damit keine umbenannten Dokumente an ChatGPT gehen.
            try { Preview.Extension(File.ReadAllBytes(path)); }
            catch (Exception e) when (e is NotSupportedException or FileFormatException or System.Runtime.InteropServices.COMException or ArgumentException or OverflowException)
            { throw new BridgeException("Das ist kein lesbares PNG-, JPG-, GIF- oder WebP-Bild: " + path); }
        }
    }

    static Result Store(Job job, TurnResult turn)
    {
        var image = turn.Image!;
        byte[] bytes;
        if ((string?)image["savedPath"] is { Length: > 0 } saved && File.Exists(saved)) bytes = File.ReadAllBytes(saved);
        else if ((string?)image["result"] is { Length: > 0 } base64) bytes = Convert.FromBase64String(base64);
        else throw new BridgeException("ChatGPT hat ein Bild gemeldet, aber keine Bilddatei geliefert.");

        string extension;
        try { extension = Preview.Extension(bytes); }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or System.Runtime.InteropServices.COMException)
        { throw new BridgeException("ChatGPT hat eine Datei geliefert, die kein lesbares Bild ist."); }

        var name = $"{DateTime.Now:yyyy-MM-dd} {SafeName(job.Order.Title)}";
        var path = WriteNew(Paths.Images(), name, extension, bytes);
        string? copy = null, note = null;
        if (job.Order.CopyTo is { } folder)
            try { copy = WriteNew(folder, SafeName(job.Order.Title), extension, bytes); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { note = "Das Kopieren in den Projektordner hat nicht geklappt: " + e.Message; }

        var done = new Result(job.Id, job.Order.Title, turn.ConversationId, path, copy, note, null, job.Order.Project, Hint(job.Order, turn));
        Directory.CreateDirectory(Paths.Jobs);
        foreach (var old in new DirectoryInfo(Paths.Jobs).GetFiles("job-*.json").Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-60)))
            old.Delete();
        Paths.WriteAtomic(Path.Combine(Paths.Jobs, job.Id + ".json"), JsonSerializer.Serialize(done));
        return done;
    }

    /// <summary>Überschreibt nie eine vorhandene Datei.</summary>
    static string WriteNew(string folder, string name, string extension, byte[] bytes)
    {
        for (var n = 1; ; n++)
        {
            var path = Path.Combine(folder, n == 1 ? name + extension : $"{name} ({n}){extension}");
            if (n < 1000 && File.Exists(path)) continue;
            try
            {
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                file.Write(bytes);
                return path;
            }
            catch (IOException) when (n < 1000 && File.Exists(path)) { }
        }
    }

    static string SafeName(string title)
    {
        var bad = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToHashSet();
        var name = new string(title.Select(c => bad.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray());
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > 60) name = name[..60];
        name = name.Trim(' ', '.');
        // Reservierte Gerätenamen wie CON oder NUL sind unter Windows keine gültigen Dateinamen.
        return name.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(name, @"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "Bild " + name : name;
    }

    static void CheckCopyFolder(string folder, Settings settings)
    {
        if (!settings.AllowCopy) throw new BridgeException("Der Nutzer hat den Austausch von Bilddateien nicht erlaubt. Lass copy_to_folder weg.");
        if (!Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\") || folder.StartsWith("//") || !Directory.Exists(folder))
            throw new BridgeException("copy_to_folder muss ein vorhandener Ordner auf diesem PC sein (voller Pfad, z. B. C:\\Projekte\\Website\\bilder).");
        var full = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        foreach (var special in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                     Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.Startup })
            if (Environment.GetFolderPath(special) is { Length: > 0 } s && full.StartsWith(s + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new BridgeException("In Systemordner kopiert BridgeOne keine Bilder.");
    }
}

/// <summary>Verkleinert Bilder für den Chat. Das Original bleibt unverändert auf der Platte.</summary>
static class Preview
{
    const int MaxBytes = 480_000; // Claude nimmt pro Antwort höchstens rund 1 MB an, Base64 bläht um ein Drittel auf.

    static BitmapFrame Decode(byte[] bytes) =>
        BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];

    public static string Extension(byte[] bytes)
    {
        Decode(bytes);
        return bytes switch
        {
            [0x89, 0x50, ..] => ".png", [0xFF, 0xD8, ..] => ".jpg", [0x47, 0x49, 0x46, ..] => ".gif",
            [0x52, 0x49, 0x46, 0x46, ..] => ".webp", _ => throw new NotSupportedException(),
        };
    }

    public static byte[] Jpeg(string path)
    {
        var frame = Decode(File.ReadAllBytes(path));
        foreach (var (edge, quality) in new[] { (1024, 88), (1024, 75), (896, 70), (768, 60), (512, 50) })
        {
            var scale = Math.Min(1.0, (double)edge / Math.Max(frame.PixelWidth, frame.PixelHeight));
            var small = new FormatConvertedBitmap(new TransformedBitmap(frame, new ScaleTransform(scale, scale)), PixelFormats.Bgra32, null, 0);
            int w = small.PixelWidth, h = small.PixelHeight, stride = w * 4;
            var pixels = new byte[stride * h];
            small.CopyPixels(pixels, stride, 0);
            for (var i = 0; i < pixels.Length; i += 4) // JPEG kennt keine Transparenz: auf Weiß legen
            {
                var a = pixels[i + 3];
                if (a == 255) continue;
                for (var c = 0; c < 3; c++) pixels[i + c] = (byte)((pixels[i + c] * a + 255 * (255 - a)) / 255);
                pixels[i + 3] = 255;
            }
            var encoder = new JpegBitmapEncoder { QualityLevel = quality };
            encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(
                BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, stride), PixelFormats.Bgr24, null, 0)));
            using var output = new MemoryStream();
            encoder.Save(output);
            if (output.Length <= MaxBytes || edge == 512) return output.ToArray();
        }
        throw new InvalidOperationException();
    }
}
