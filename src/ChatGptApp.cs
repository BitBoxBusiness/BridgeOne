using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BridgeOne;

/// <summary>
/// Zeigt ein Gespräch in der ChatGPT-App. Weg: der von OpenAI dokumentierte Link codex://threads/ID.
/// Eine offene App benutzt dafür ihr vorhandenes Fenster.
/// </summary>
static class ChatGptApp
{
    static readonly TimeSpan Active = TimeSpan.FromSeconds(5), Pause = TimeSpan.FromSeconds(1.2), Patience = TimeSpan.FromSeconds(20), Quiet = TimeSpan.FromSeconds(15);
    static readonly SemaphoreSlim one = new(1, 1);

    /// <param name="latest">false, sobald im selben Gespräch ein weiterer Auftrag begonnen hat. Dann öffnet dieser.</param>
    public static async Task Show(string id, Func<bool> latest)
    {
        await Task.Delay(Quiet);
        await one.WaitAsync();
        try
        {
            using (var link = Registry.ClassesRoot.OpenSubKey("codex")) if (link is null) return; // App nicht installiert
            // Spiel, Vollbildvideo oder Präsentation: nicht stören. Das Gespräch steht trotzdem in der Verlaufsleiste.
            if (SHQueryUserNotificationState(out var state) == 0 && state is (2 or 3 or 4)) return;
            var busy = Idle() < Active;
            for (var since = Stopwatch.StartNew(); busy && Idle() < Pause && since.Elapsed < Patience;) await Task.Delay(100);
            if (!latest() || !Settings.Load().ShowChats) return;
            var before = GetForegroundWindow();
            Process.Start(new ProcessStartInfo("codex://threads/" + id) { UseShellExecute = true })?.Dispose();
            if (busy && before != 0 && !IsChatGpt(before)) await Task.Factory.StartNew(() => GiveBack(before), TaskCreationOptions.LongRunning);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or System.Security.SecurityException) { }
        finally { one.Release(); }
    }

    /// <summary>Der Nutzer arbeitet gerade: Holt sich die App den Vordergrund, bekommt sein Fenster ihn gleich zurück.</summary>
    static void GiveBack(nint before)
    {
        PeekMessage(out _, 0, 0, 0, 0); // legt die Nachrichtenschlange an, ohne die AttachThreadInput scheitert
        var mine = GetCurrentThreadId();
        Stopwatch? back = null;
        for (var since = Stopwatch.StartNew(); since.Elapsed < TimeSpan.FromSeconds(4); Thread.Sleep(25))
        {
            var now = GetForegroundWindow();
            if (now == before && since.Elapsed > TimeSpan.FromSeconds(3)) return;
            if (now == before && back?.ElapsedMilliseconds > 700) return;
            if (now == 0 || now == before) continue;
            if (!IsChatGpt(now)) return; // Der Nutzer hat selbst gewechselt
            // Windows setzt den Wechsel erst nach etwa 0,1 Sekunden um, deshalb so lange versuchen, bis er wirkt.
            back ??= Stopwatch.StartNew();
            var theirs = GetWindowThreadProcessId(now, out var _);
            var attached = AttachThreadInput(mine, theirs, true);
            SetForegroundWindow(before);
            if (attached) AttachThreadInput(mine, theirs, false);
        }
    }

    static bool IsChatGpt(nint window)
    {
        GetWindowThreadProcessId(window, out var id);
        try { using var p = Process.GetProcessById((int)id); return p.ProcessName.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    static TimeSpan Idle()
    {
        var info = new LastInput { Size = 8 };
        return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.MaxValue;
    }

    [StructLayout(LayoutKind.Sequential)] struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; }
    [DllImport("user32.dll")] static extern bool PeekMessage(out Message message, nint window, uint min, uint max, uint remove);
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
}
