using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace BridgeOne;

/// <summary>Holt beim ersten Start das offizielle Codex-Programm von OpenAI. So bleibt Setup.exe klein.</summary>
static class CodexDownload
{
    public const string Version = "0.179.0";
    const string Url = "https://registry.npmjs.org/@openai/codex/-/codex-" + Version + "-win32-x64.tgz";
    const string Sha512 = "fb93d6a12cdcccfe29ab9222053492c9099ed246e9601458a8a6e967c971907dc89c46bddd694785810027fc967a6d73136fd86e81de178860a120bc023fa676";
    const string Prefix = "package/vendor/x86_64-pc-windows-msvc/";

    public static bool Needed => !File.Exists(Paths.Codex);

    /// <summary>progress: 0 bis 1.</summary>
    public static async Task Run(Action<double> progress, CancellationToken cancel)
    {
        var root = AppContext.BaseDirectory;
        var archive = Path.Combine(root, "codex-download.tmp");
        var unpacked = Path.Combine(root, "codex-entpackt.tmp");
        try
        {
            if (new DriveInfo(root).AvailableFreeSpace < 1_200_000_000)
                throw new BridgeException("Auf deinem PC ist zu wenig Platz frei. BridgeOne braucht für die Einrichtung etwa 1,2 GB.");
            await Fetch(archive, progress, cancel);
            await using (var check = File.OpenRead(archive))
                if (!Convert.ToHexString(await SHA512.HashDataAsync(check, cancel)).Equals(Sha512, StringComparison.OrdinalIgnoreCase))
                    throw new BridgeException("Die heruntergeladene Datei ist unvollständig oder verändert. Sie wurde gelöscht. Bitte noch einmal versuchen.");
            if (Directory.Exists(unpacked)) Directory.Delete(unpacked, true);
            await Task.Run(() => Unpack(archive, unpacked, cancel), cancel);
            foreach (var old in Directory.GetDirectories(root, "codex-*").Where(d => d != unpacked)) Directory.Delete(old, true);
            Directory.Move(unpacked, Paths.CodexFolder);
            progress(1);
        }
        catch (Exception e) when (e is HttpRequestException or TimeoutException || e is OperationCanceledException && !cancel.IsCancellationRequested)
        { throw new BridgeException("Der Download hat nicht geklappt. Prüfe deine Internetverbindung und versuche es noch einmal."); }
        finally
        {
            try { File.Delete(archive); if (Directory.Exists(unpacked)) Directory.Delete(unpacked, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    static async Task Fetch(string archive, Action<double> progress, CancellationToken cancel)
    {
        using var http = new HttpClient();
        using var response = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 150_000_000;
        await using var source = await response.Content.ReadAsStreamAsync(cancel);
        await using var target = File.Create(archive);
        var buffer = new byte[1 << 17];
        long done = 0;
        while (true)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            idle.CancelAfter(TimeSpan.FromSeconds(60));
            int n;
            try { n = await source.ReadAsync(buffer, idle.Token); }
            catch (IOException e) { throw new HttpRequestException(e.Message, e); }
            if (n == 0) return;
            await target.WriteAsync(buffer.AsMemory(0, n), cancel);
            done += n;
            progress(Math.Min(.92, .92 * done / total));
        }
    }

    static void Unpack(string archive, string folder, CancellationToken cancel)
    {
        using var tar = new TarReader(new GZipStream(File.OpenRead(archive), CompressionMode.Decompress));
        while (tar.GetNextEntry() is { } entry)
        {
            cancel.ThrowIfCancellationRequested();
            // Die Sprachfunktion von Codex braucht BridgeOne nicht.
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || !entry.Name.StartsWith(Prefix) || entry.Name.Contains("/voice/")) continue;
            var path = Path.GetFullPath(Path.Combine(folder, entry.Name[Prefix.Length..]));
            if (!path.StartsWith(folder + Path.DirectorySeparatorChar)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, true);
        }
    }
}
