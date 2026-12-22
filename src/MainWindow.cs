using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace BridgeOne;

sealed class MainWindow : Window
{
    readonly StackPanel page = new() { Margin = new Thickness(26, 22, 26, 26) };
    readonly BridgeView bridge = new();
    Settings settings = Settings.Load();
    CancellationTokenSource work = new();
    string? accountProblem;
    Account? account;

    public MainWindow()
    {
        Title = "BridgeOne";
        Width = 420; MinHeight = 440; MaxHeight = SystemParameters.WorkArea.Height; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.CanMinimize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ui.Back; UseLayoutRounding = true;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/bridgeone.ico"));
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new StackPanel { Children = { bridge, page } }, Focusable = false };
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        var connected = ClaudeApp.IsConnected;
        var changed = 0;
        refresh.Tick += (_, _) =>
        {
            // Erst beim zweiten Mal glauben: Schreibt Claude gerade seine Einstellungen, ist die Datei kurz nicht lesbar.
            changed = ClaudeApp.IsConnected == connected ? 0 : changed + 1;
            if (!onMain || changed < 2) return;
            connected = !connected;
            changed = 0;
            ShowMain();
        };
        refresh.Start();
        Closed += (_, _) => work.Cancel();
        SourceInitialized += (_, _) =>
        {
            // Titelleiste geht in den Abendhimmel über (Windows 11). Ältere Systeme ignorieren das.
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var dark = 1;
            var color = Ui.Night.Color.R | Ui.Night.Color.G << 8 | Ui.Night.Color.B << 16;
            _ = DwmSetWindowAttribute(handle, 20, ref dark, 4);
            _ = DwmSetWindowAttribute(handle, 35, ref color, 4);
        };
        Loaded += (_, _) =>
        {
            if (CodexDownload.Needed) _ = Prepare(); else Begin();
        };
    }

    bool onMain;

    void Show(params UIElement[] elements)
    {
        onMain = false;
        page.Children.Clear();
        foreach (var e in elements) page.Children.Add(e);
    }

    CancellationToken NewWork()
    {
        work.Cancel();
        work = new CancellationTokenSource();
        return work.Token;
    }

    static UIElement[] Header(int step, string title, string text) =>
        [Ui.Steps(step), Ui.Text($"Schritt {step} von 3", 13, Ui.Soft), Ui.Text(title, 23, bold: true, top: 2), Ui.Text(text, 14.5, Ui.Soft, top: 6)];

    void Change(Settings next)
    {
        try { next.Save(); settings = next; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { MessageBox.Show(this, "Die Einstellung konnte nicht gespeichert werden:\n" + e.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    static string Friendly(Exception e) => e is BridgeException ? e.Message : "Unerwarteter Fehler: " + e.Message;

    void Begin()
    {
        if (settings.SetupDone) { ShowMain(); _ = CheckAccount(); }
        else _ = ShowChatGpt();
    }

    // ---------- Erster Start: Codex holen ----------

    async Task Prepare()
    {
        var cancel = NewWork();
        bridge.Set(claude: false, gpt: false);
        var bar = new ProgressBar { Height = 8, Maximum = 1, Foreground = Ui.Gpt, Background = Ui.Off, BorderThickness = new Thickness(0) };
        System.Windows.Automation.AutomationProperties.SetName(bar, "Fortschritt");
        var label = Ui.Text("0 %", 13, Ui.Soft, top: 8);
        Show(Ui.Text("BridgeOne wird vorbereitet", 23, bold: true),
            Ui.Text("BridgeOne lädt einmalig das offizielle Codex-Programm von OpenAI (rund 170 MB). Danach meldest du dich an.", 14.5, Ui.Soft, top: 6), Space(22), bar, label);
        var progress = new Progress<double>(v => { bar.Value = v; label.Text = v < .92 ? $"{v:P0}" : "Wird entpackt …"; });
        try { await Task.Run(() => CodexDownload.Run(((IProgress<double>)progress).Report, cancel)); }
        catch (OperationCanceledException) { return; }
        catch (Exception e)
        {
            Show(Ui.Text("Das hat nicht geklappt", 23, bold: true), Ui.Text(Friendly(e), 14.5, Ui.Bad, top: 6), Space(12), Ui.Button("Noch einmal versuchen", () => _ = Prepare()));
            return;
        }
        Begin();
    }

    // ---------- Schritt 1: ChatGPT ----------

    async Task ShowChatGpt(string? error = null)
    {
        var cancel = NewWork();
        var intro = "Du meldest dich auf der offiziellen Seite von OpenAI an und nutzt dein eigenes Abo. BridgeOne sieht dein Passwort nicht.";
        bridge.Set(claude: false, gpt: false);
        Show([.. Header(1, "Mit ChatGPT anmelden", intro), Ui.Text("Prüfe, ob du schon angemeldet bist …", 14, Ui.Soft, top: 24)]);
        account = null;
        var apiKey = false;
        try
        {
            await using var codex = await CodexClient.StartAsync(cancel: cancel);
            account = await ChatGpt.ReadAccount(codex, cancel);
        }
        catch (ChatGpt.WrongLogin) { apiKey = true; }
        catch (OperationCanceledException) { return; }
        catch (Exception e) { error ??= Friendly(e); }
        if (cancel.IsCancellationRequested) return;

        if (account is not null)
        {
            bridge.Set(claude: false, gpt: true);
            Show([.. Header(1, "Mit ChatGPT angemeldet", $"Angemeldet als {account.Email} ({PlanName(account.Plan)})."),
                Space(20), Ui.Button("Weiter", ShowClaude), Ui.Button("Mit anderem Konto anmelden", () => _ = Login(), false)]);
            return;
        }
        List<UIElement> all = [.. Header(1, "Mit ChatGPT anmelden", intro), Space(16)];
        if (apiKey) all.Add(Ui.Panel(Ui.Text("Codex ist auf diesem PC mit einem API-Key angemeldet. Die Anmeldung mit ChatGPT ersetzt ihn, auch für Codex selbst.")));
        if (error is not null) all.Add(Ui.Text(error, 14, Ui.Bad));
        all.Add(Ui.Button("Mit ChatGPT anmelden", () => _ = Login()));
        Show([.. all]);
    }

    async Task Login()
    {
        var cancel = NewWork();
        Show([.. Header(1, "Anmeldung im Browser", "Dein Browser hat die Anmeldeseite von OpenAI geöffnet. Melde dich dort an und komm danach hierher zurück."),
            Space(20), Ui.Button("Abbrechen", () => _ = ShowChatGpt(), false)]);
        try
        {
            await using var codex = await CodexClient.StartAsync(cancel: cancel);
            account = await ChatGpt.Login(codex, url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(), cancel);
            accountProblem = null;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) { if (!cancel.IsCancellationRequested) await ShowChatGpt(Friendly(e)); return; }
        if (cancel.IsCancellationRequested) return;
        Activate();
        await ShowChatGpt();
    }

    static string PlanName(string plan) => plan switch
    {
        "free" => "Free", "go" => "Go", "plus" => "Plus", "pro" or "prolite" or "promax" => "Pro", "team" or "business" => "Business",
        "enterprise" => "Enterprise", "edu" => "Edu", _ => "ChatGPT",
    };

    // ---------- Schritt 2: Claude ----------

    void ShowClaude() => ShowClaude(null);

    void ShowClaude(string? error)
    {
        NewWork();
        bridge.Set(claude: false, gpt: account is not null);
        if (!ClaudeApp.IsInstalled)
        {
            Show([.. Header(2, "Claude nicht gefunden", "Installiere zuerst die Claude-Desktop-App von claude.ai/download, öffne sie einmal und melde dich dort an."),
                Space(20), Ui.Button("Noch einmal suchen", ShowClaude), Ui.Button("Zurück", () => _ = ShowChatGpt(), false)]);
            return;
        }
        List<UIElement> all = [.. Header(2, "Mit Claude verbinden", "BridgeOne trägt sich in deine Claude-Desktop-App ein. Deine anderen Verbindungen bleiben, wie sie sind."), Space(16)];
        if (ClaudeApp.IsRunning)
            all.Add(Ui.Panel(Ui.Text("Claude wird dabei kurz geschlossen und neu geöffnet. Arbeitet Claude gerade an etwas? Dann warte, bis es fertig ist.")));
        if (error is not null) all.Add(Ui.Text(error, 14, Ui.Bad, top: 12));
        all.Add(Ui.Button("Mit Claude verbinden", () => _ = Connect()));
        all.Add(Ui.Button("Zurück", () => _ = ShowChatGpt(), false));
        Show([.. all]);
    }

    async Task Connect()
    {
        var cancel = NewWork();
        Show([.. Header(2, "Verbinde …", "Claude wird neu geöffnet und meldet sich dann bei BridgeOne. Das kann bis zu einer Minute dauern.")]);
        string? problem = null;
        var since = DateTimeOffset.UtcNow;
        try
        {
            await ClaudeApp.Stop();
            ClaudeApp.Connect();
        }
        catch (Exception e) when (e is BridgeException or IOException or UnauthorizedAccessException) { ShowClaude(Friendly(e)); return; }
        try { ClaudeApp.Start(); }
        catch (BridgeException e) { problem = e.Message; }

        for (var i = 0; i < 60; i++)
        {
            if (ClaudeApp.LastSeen > since)
            {
                Activate();
                bridge.Set(claude: true, gpt: true);
                Show([.. Header(2, "Mit Claude verbunden", "Claude hat sich bei BridgeOne gemeldet. Die Verbindung steht."), Space(20), Ui.Button("Weiter", ShowPermissions)]);
                return;
            }
            try { await Task.Delay(1000, cancel); } catch (OperationCanceledException) { return; }
        }
        Show([.. Header(2, "Claude hat sich noch nicht gemeldet", (problem is null ? "" : problem + " ") +
                "BridgeOne ist eingetragen. Öffne Claude, melde dich dort an und klicke dann auf „Noch einmal prüfen“."),
            Space(20), Ui.Button("Noch einmal prüfen", () => _ = Recheck(since)), Ui.Button("Neu verbinden", ShowClaude, false), Ui.Button("Trotzdem weiter", ShowPermissions, false)]);
    }

    async Task Recheck(DateTimeOffset since)
    {
        if (ClaudeApp.LastSeen > since) { ShowPermissions(); return; }
        await Task.Yield();
        ShowClaude("Claude hat sich noch nicht gemeldet. Verbinde BridgeOne noch einmal.");
    }

    // ---------- Schritt 3: Berechtigungen ----------

    void ShowPermissions()
    {
        NewWork();
        var setup = !settings.SetupDone;
        bridge.Set(claude: ClaudeApp.IsConnected, gpt: accountProblem is null);
        var draft = settings;
        void Render()
        {
            var rules = new StackPanel { Children = {
                Ui.Switch("ChatGPT von sich aus fragen", "Etwa für eine zweite Meinung oder eine Recherche.", draft.AllowAsk, v => draft = draft with { AllowAsk = v }), Ui.Divider(),
                Ui.Switch("Selbst Bilder holen", "Wenn ein Projekt ein Bild braucht.", draft.AllowAutomatic,
                    v => { draft = draft with { AllowAutomatic = v, MaxAutomatic = Math.Max(1, draft.MaxAutomatic) }; Render(); }) } };
            if (draft.AllowAutomatic)
            {
                rules.Children.Add(Ui.Text("Höchstens pro Aufgabe:", 13, Ui.Soft, top: 10));
                rules.Children.Add(Ui.Numbers(draft.MaxAutomatic, n => { draft = draft with { MaxAutomatic = n }; Render(); }));
            }
            rules.Children.Add(Ui.Divider());
            rules.Children.Add(Ui.Switch("Bilddateien austauschen", "Bilder in Projektordner kopieren und Bilder vom PC an ChatGPT schicken.", draft.AllowCopy, v => draft = draft with { AllowCopy = v }));
            UIElement[] head = setup ? Header(3, "Was darf Claude?", "Worum du selbst bittest, ist immer erlaubt.")
                : [Ui.Text("Was darf Claude?", 23, bold: true), Ui.Text("Worum du selbst bittest, ist immer erlaubt.", 14.5, Ui.Soft, top: 6)];
            // Gilt sofort, auch ohne "Speichern"
            var chats = Ui.Switch("Chats in ChatGPT anzeigen", "Öffnet das Gespräch in der ChatGPT-App unter Codex. Gilt sofort.", draft.ShowChats,
                v => { draft = draft with { ShowChats = v }; Change(settings with { ShowChats = v }); });
            List<UIElement> all = [.. head, Ui.Panel(rules, 16), Ui.Panel(chats), Space(4),
                Ui.Button(setup ? "Fertig" : "Speichern", () => { Change(setup ? draft with { SetupDone = true, Enabled = true } : draft with { Enabled = settings.Enabled }); ShowMain(); if (setup) _ = CheckAccount(); })];
            if (!setup)
            {
                all.Add(Ui.Button("ChatGPT und Claude neu verbinden", () => _ = ShowChatGpt(), false));
                all.Add(Ui.Link("Abbrechen", ShowMain));
            }
            Show([.. all]);
        }
        Render();
    }

    // ---------- Hauptfenster ----------

    void ShowMain() => ShowMain(false);

    void ShowMain(bool toggled)
    {
        var on = settings.Enabled;
        var connected = ClaudeApp.IsConnected;
        bridge.Set(claude: connected, gpt: accountProblem is null, open: on && connected && accountProblem is null);
        var ready = connected && accountProblem is null;
        var title = !on ? "Ausgeschaltet" : ready ? "Eingeschaltet" : "Nicht bereit";
        var detail = !on ? "Claude und ChatGPT sind getrennt." : ready ? "Claude und ChatGPT arbeiten zusammen." : "Die Verbindung ist unterbrochen.";
        List<UIElement> all = [Ui.Power(on, title, detail, toggled, () => { Change(settings with { Enabled = !settings.Enabled }); ShowMain(true); })];
        if (accountProblem is not null) all.Add(Ui.Panel(new StackPanel { Children = { Ui.Text(accountProblem), Ui.Button("Mit ChatGPT anmelden", () => _ = ShowChatGpt()) } }, 20));
        if (!connected) all.Add(Ui.Panel(new StackPanel { Children = { Ui.Text("BridgeOne ist nicht mehr mit Claude verbunden."), Ui.Button("Neu verbinden", ShowClaude) } }, 20));
        var images = Ui.Row("\uE8B9", "Bilder", () => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { Paths.Images() } })?.Dispose());
        var options = Ui.Row("\uE713", "Einstellungen", ShowPermissions);
        var rows = Ui.Panel(new StackPanel { Children = { images, options } }, 18);
        rows.Padding = new Thickness(4);
        all.Add(rows);
        Show([.. all]);
        onMain = true;
    }

    /// <summary>Prüft im Hintergrund, ob die ChatGPT-Anmeldung noch gilt.</summary>
    async Task CheckAccount()
    {
        try
        {
            await using var codex = await CodexClient.StartAsync();
            accountProblem = await ChatGpt.ReadAccount(codex) is null ? "Du bist nicht mehr mit ChatGPT angemeldet." : null;
        }
        catch (Exception e) { accountProblem = Friendly(e); }
        if (onMain) ShowMain();
    }

    static UIElement Space(double height) => new Border { Height = height };

    public static void BringExistingToFront()
    {
        var window = FindWindow(null, "BridgeOne");
        if (window == 0) return;
        ShowWindow(window, 9);
        SetForegroundWindow(window);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string? cls, string title);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);
}
