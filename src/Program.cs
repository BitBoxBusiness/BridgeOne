using System.IO;
using System.Windows;

namespace BridgeOne;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // Claude reicht nur wenige Umgebungsvariablen weiter; WPF erwartet "windir".
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("windir")))
            Environment.SetEnvironmentVariable("windir", Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        switch (args.FirstOrDefault())
        {
            case "--mcp":
                new McpServer().Run().GetAwaiter().GetResult();
                return 0;
            case "--disconnect": // vom Deinstallationsprogramm
                try { ClaudeApp.Disconnect(); return 0; }
                catch (Exception e) when (e is BridgeException or IOException or UnauthorizedAccessException) { return 1; }
        }
        using var single = new Mutex(true, @"Local\BridgeOne.Window", out var first);
        if (!first) { MainWindow.BringExistingToFront(); return 0; }
        return new Application().Run(new MainWindow());
    }
}
