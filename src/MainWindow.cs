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
    readonly StackPanel page = new() { Margin = new Thickness(24, 14, 24, 26) };
    readonly BridgeView bridge = new();
    Settings settings = Settings.Load();
    CancellationTokenSource work = new();
    Account? account;

    /// <summary>Zuletzt geprüfter Stand eines Kontos.</summary>
    record State(string? Problem, List<UsageWindow> Usage);
    readonly Dictionary<string, State> states = [];
    string? accountsProblem;
    Accounts accounts = new() { Items = [new Login("", "Hauptkonto")] };

    /// <summary>Gilt für neue Projekte und damit für die Anzeige oben im Fenster.</summary>
    string? Problem => accountsProblem ?? states.GetValueOrDefault(accounts.Default)?.Problem;

    public MainWindow()
    {
        Title = "BridgeOne";
        Width = 440; MinHeight = 440; MaxHeight = SystemParameters.WorkArea.Height; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.CanMinimize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ui.Glass ? System.Windows.Media.Brushes.Transparent : Ui.Back; UseLayoutRounding = true;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/bridgeone.ico"));
        Content = new Grid { Children = { Ui.Backdrop(), new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new StackPanel { Children = { bridge, page } }, Focusable = false } } };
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
        var usage = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        usage.Tick += (_, _) => { if (onMain && WindowState != WindowState.Minimized) _ = CheckAccounts(); };
        usage.Start();
        Closed += (_, _) => work.Cancel();
        SourceInitialized += (_, _) =>
        {
            // Titelleiste in der Farbe des Fensters (Windows 11). Ältere Systeme ignorieren das.
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var dark = Ui.Dark ? 1 : 0;
            var color = Ui.Back.Color.R | Ui.Back.Color.G << 8 | Ui.Back.Color.B << 16;
            _ = DwmSetWindowAttribute(handle, 20, ref dark, 4);
            if (!Ui.Glass) { _ = DwmSetWindowAttribute(handle, 35, ref color, 4); return; }
            // Windows zeichnet den Desktop hinter dem Fenster weich (Acryl), auch unter der Titelleiste.
            System.Windows.Interop.HwndSource.FromHwnd(handle)!.CompositionTarget!.BackgroundColor = System.Windows.Media.Colors.Transparent;
            var all = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            var acrylic = 3;
            _ = DwmExtendFrameIntoClientArea(handle, ref all);
            _ = DwmSetWindowAttribute(handle, 38, ref acrylic, 4);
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
        bridge.Visibility = Visibility.Visible;
        page.Children.Clear();
        foreach (var e in elements) page.Children.Add(e);
    }

    /// <summary>Unterseite mit Zurück-Knopf, ohne Brücke.</summary>
    void ShowPage(string back, Action goBack, string title, params UIElement[] elements)
    {
        Show([Ui.Back_(back, goBack), Ui.Title(title), .. elements]);
        bridge.Visibility = Visibility.Collapsed;
    }

    CancellationToken NewWork()
    {
        work.Cancel();
        work = new CancellationTokenSource();
        return work.Token;
    }

    static UIElement[] Header(int step, string title, string text) =>
        [Ui.Steps(step), Ui.Text($"Schritt {step} von 3", 13, Ui.Soft), Ui.Title(title), Ui.Text(text, 14.5, Ui.Soft, top: 6)];

    void Change(Settings next)
    {
        try { next.Save(); settings = next; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { MessageBox.Show(this, "Die Einstellung konnte nicht gespeichert werden:\n" + e.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    static string Friendly(Exception e) => e is BridgeException ? e.Message : "Unerwarteter Fehler: " + e.Message;

    void Begin()
    {
        LoadAccounts();
        if (settings.SetupDone) { ShowMain(); _ = CheckAccounts(); }
        else _ = ShowChatGpt();
    }

    // ---------- Erster Start: Codex holen ----------

    async Task Prepare()
    {
        var cancel = NewWork();
        bridge.Set(claude: false, gpt: false);
        var bar = new ProgressBar { Height = 6, Maximum = 1, Foreground = Ui.Accent, Background = Ui.Track, BorderThickness = new Thickness(0) };
        System.Windows.Automation.AutomationProperties.SetName(bar, "Fortschritt");
        var label = Ui.Text("0 %", 13, Ui.Soft, top: 8);
        Show(Ui.Title("BridgeOne wird vorbereitet"),
            Ui.Text("BridgeOne lädt einmalig das offizielle Codex-Programm von OpenAI (rund 170 MB). Danach meldest du dich an.", 14.5, Ui.Soft, top: 6), Space(22), bar, label);
        var progress = new Progress<double>(v => { bar.Value = v; label.Text = v < .92 ? $"{v:P0}" : "Wird entpackt …"; });
        try { await Task.Run(() => CodexDownload.Run(((IProgress<double>)progress).Report, cancel)); }
        catch (OperationCanceledException) { return; }
        catch (Exception e)
        {
            Show(Ui.Title("Das hat nicht geklappt"), Ui.Text(Friendly(e), 14.5, Ui.Bad, top: 6), Space(12), Ui.Button("Noch einmal versuchen", () => _ = Prepare()));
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
            states.Remove("");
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
        bridge.Set(claude: ClaudeApp.IsConnected, gpt: Problem is null);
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
            // Gilt sofort, auch ohne "Speichern"
            var chats = Ui.Switch("Chats in ChatGPT anzeigen", "Öffnet das Gespräch in der ChatGPT-App unter Codex. Gilt sofort.", draft.ShowChats,
                v => { draft = draft with { ShowChats = v }; Change(settings with { ShowChats = v }); });
            if (setup)
            {
                Show([.. Header(3, "Was darf Claude?", "Worum du selbst bittest, ist immer erlaubt."), Ui.Panel(rules, 16), Ui.Panel(chats), Space(4),
                    Ui.Button("Fertig", () => { Change(draft with { SetupDone = true, Enabled = true }); ShowMain(); _ = CheckAccounts(); })]);
                return;
            }
            ShowPage("BridgeOne", ShowMain, "Einstellungen", Ui.Section("Was darf Claude?"), Ui.Panel(rules, 7), Ui.Note("Worum du selbst bittest, ist immer erlaubt."),
                Ui.Section("ChatGPT-App"), Ui.Panel(chats, 7), Space(8),
                Ui.Button("Speichern", () => { Change(draft with { Enabled = settings.Enabled }); ShowMain(); }), Ui.Button("ChatGPT und Claude neu verbinden", () => _ = ShowChatGpt(), false));
        }
        Render();
    }

    // ---------- Hauptfenster ----------

    void ShowMain() => ShowMain(false);

    void ShowMain(bool toggled)
    {
        var on = settings.Enabled;
        var connected = ClaudeApp.IsConnected;
        bridge.Set(claude: connected, gpt: Problem is null, open: on && connected && Problem is null);
        var ready = connected && Problem is null;
        var title = !on ? "Ausgeschaltet" : ready ? "Eingeschaltet" : "Nicht bereit";
        var detail = !on ? "Claude und ChatGPT sind getrennt." : ready ? "Claude und ChatGPT arbeiten zusammen." : "Die Verbindung ist unterbrochen.";
        List<UIElement> all = [Ui.Power(on, title, detail, toggled, () => { Change(settings with { Enabled = !settings.Enabled }); ShowMain(true); })];
        if (accountsProblem is not null) all.Add(Ui.Panel(Ui.Text(accountsProblem, color: Ui.Bad)));
        if (!connected) all.Add(Ui.Panel(new StackPanel { Children = { Ui.Text("BridgeOne ist nicht mehr mit Claude verbunden."), Ui.Button("Neu verbinden", ShowClaude) } }));
        all.Add(Ui.Section(accounts.Items.Count == 1 ? "ChatGPT-Konto" : "ChatGPT-Konten"));
        all.Add(Ui.Group([.. accounts.Items.Select(AccountRow), Ui.Row("\uE710", "Konto hinzufügen", ShowAdd)]));
        all.Add(Ui.Group([Ui.Row("\uE8B7", "Projekte", ShowProjects), Ui.Row("\uE8B9", "Bilder", () => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { Paths.Images() } })?.Dispose()),
            Ui.Row("\uE713", "Einstellungen", ShowPermissions)], 16));
        Show([.. all]);
        onMain = true;
    }

    // ---------- ChatGPT-Konten ----------

    void LoadAccounts()
    {
        try { accounts = Accounts.Load(); accountsProblem = null; }
        catch (BridgeException e) { accountsProblem = e.Message; }
    }

    bool Change(Accounts next)
    {
        try { next.Save(); accounts = next; return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { Warn("Das Konto konnte nicht gespeichert werden:\n" + e.Message); return false; }
    }

    void Warn(string text) => MessageBox.Show(this, text, Title, MessageBoxButton.OK, MessageBoxImage.Warning);

    static string Describe(Login login) => login.Email.Length == 0 ? "Codex-Anmeldung dieses PCs" : $"{login.Email} · {PlanName(login.Plan)}";

    StackPanel AccountInfo(Login login, bool detail)
    {
        var state = states.GetValueOrDefault(login.Id);
        var info = new StackPanel { Children = { Ui.Text(Describe(login), 12.5, Ui.Soft) } };
        if (state?.Problem is { } problem) info.Children.Add(Ui.Text(problem, 12.5, Ui.Bad, top: 2));
        else if (state is null) info.Children.Add(Ui.Text("Kontingent wird geprüft …", 12.5, Ui.Soft, top: 2));
        // In der Übersicht nur das knappste Zeitfenster, auf der Kontoseite alle
        else foreach (var window in detail ? state.Usage : state.Usage.OrderByDescending(w => w.Used).Take(1)) info.Children.Add(Ui.Usage(window));
        return info;
    }

    UIElement AccountRow(Login login) => Ui.Row("\uE77B", login.Name + (accounts.Items.Count > 1 && login.Id == accounts.Default ? " · Standard" : ""),
        () => ShowAccount(login.Id), below: AccountInfo(login, false));

    void ShowAccount(string id)
    {
        NewWork();
        if (accounts.Find(id) is not { } login) { ShowMain(); return; }
        var name = Ui.Input(login.Name, "Name des Kontos");
        void Rename()
        {
            var text = string.Join(' ', name.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (text.Length == 0 || accounts.Find(id) is not { } now || now.Name == text) return;
            if (accounts.Items.Any(i => i.Id != id && i.Name.Equals(text, StringComparison.CurrentCultureIgnoreCase))) { Warn("So heißt schon ein anderes Konto."); return; }
            Change(accounts.With(now with { Name = text }));
        }
        name.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Rename(); ShowMain(); } };
        List<UIElement> all = [Ui.Panel(new StackPanel { Children = { Ui.Text("Name", 12.5, Ui.Soft), name, Space(10), AccountInfo(login, true) } })];
        if (accounts.Items.Count > 1)
        {
            all.Add(Ui.Panel(Ui.Switch("Standardkonto", "Neue Projekte beginnen mit diesem Konto.", id == accounts.Default, on =>
            {
                Rename();
                Change(accounts with { Default = on ? id : "" });
                ShowAccount(id);
            })));
            if (id == "" && accounts.Default == "") ((UIElement)((Border)all[^1]).Child).IsEnabled = false; // Eins muss es sein: dafür beim anderen einschalten
        }
        all.Add(Ui.Note(id == "" ? "Dieses Konto nutzt auch die ChatGPT-App auf diesem PC. Seine Gespräche siehst du dort."
            : "Gespräche dieses Kontos erscheinen nicht in der ChatGPT-App, weil sie im Hauptkonto angemeldet ist."));
        all.Add(Space(8));
        all.Add(Ui.Button("Neu anmelden", () => { Rename(); if (id == "") _ = ShowChatGpt(); else _ = LoginMore(id); }, false));
        if (id != "") all.Add(Ui.Button("Konto entfernen", () => _ = Remove(login), false));
        ShowPage("BridgeOne", () => { Rename(); ShowMain(); }, login.Name, [.. all]);
    }

    void ShowAdd()
    {
        NewWork();
        ShowPage("BridgeOne", ShowMain, "Konto hinzufügen",
            Ui.Text("Zum Beispiel ein eigenes Konto für die Arbeit. Du meldest dich auf der offiziellen Seite von OpenAI an. BridgeOne sieht dein Passwort nicht.", 14.5, Ui.Soft, top: 6),
            Ui.Panel(Ui.Text("Bist du im Browser schon bei ChatGPT angemeldet, wähle auf der Seite das andere Konto aus.")),
            Ui.Note("Danach legst du unter Projekte fest, welches Projekt welches Konto nutzt. BridgeOne wechselt nie von selbst: OpenAI erlaubt nicht, Limits mit weiteren Konten zu umgehen."),
            Space(10), Ui.Button("Mit ChatGPT anmelden", () => _ = LoginMore(null)));
    }

    /// <summary>Meldet ein weiteres Konto an. id null: ein neues.</summary>
    async Task LoginMore(string? id)
    {
        var cancel = NewWork();
        var mine = id ?? Accounts.NewId();
        Action back = id is null ? ShowAdd : () => ShowAccount(mine);
        ShowPage("Abbrechen", back, "Anmeldung im Browser", Ui.Text("Dein Browser hat die Anmeldeseite von OpenAI geöffnet. Melde dich dort an und komm danach hierher zurück.", 14.5, Ui.Soft, top: 6));
        string? error = null;
        var added = false;
        try
        {
            Account signed;
            await using (var codex = await CodexClient.StartAsync(account: mine, cancel: cancel))
                signed = await ChatGpt.Login(codex, url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(), cancel);
            if (id is null && await IsKnown(signed, cancel)) error = $"{signed.Email} ist schon eingetragen. Wähle auf der Anmeldeseite ein anderes Konto.";
            else if (!cancel.IsCancellationRequested)
            {
                var number = accounts.Items.Count + 1;
                while (accounts.Items.Any(i => i.Name == $"Konto {number}")) number++;
                var login = (accounts.Find(mine) ?? new Login(mine, $"Konto {number}")) with { Email = signed.Email, Plan = signed.Plan };
                added = Change(accounts.With(login));
                states.Remove(mine);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { error = Friendly(e); }
        finally { if (id is null && !added) DeleteFiles(mine); }
        if (cancel.IsCancellationRequested) return;
        Activate();
        if (error is not null) { back(); Warn(error); return; }
        ShowAccount(mine);
        await CheckAccounts();
        if (!cancel.IsCancellationRequested) ShowAccount(mine);
    }

    /// <summary>Gleiche Adresse und gleicher Tarif: dasselbe Konto. Eine Adresse kann aber privat und im Business-Bereich gelten.</summary>
    async Task<bool> IsKnown(Account signed, CancellationToken cancel)
    {
        bool Same(string email, string plan) => email.Equals(signed.Email, StringComparison.OrdinalIgnoreCase) && plan == signed.Plan;
        if (accounts.Items.Any(i => i.Id != "" && Same(i.Email, i.Plan))) return true;
        await using var codex = await CodexClient.StartAsync(cancel: cancel);
        try { return await ChatGpt.ReadAccount(codex, cancel) is { } main && Same(main.Email, main.Plan); }
        catch (ChatGpt.WrongLogin) { return false; }
    }

    async Task Remove(Login login)
    {
        var projects = Projects.All().Where(p => p.Account == login.Id).Select(p => p.Name).ToList();
        var rest = accounts.Default == login.Id ? accounts with { Default = "" } : accounts;
        var text = $"„{login.Name}“ aus BridgeOne entfernen?\n\nDie Anmeldung und die Gespräche, die BridgeOne mit diesem Konto geführt hat, werden auf diesem PC gelöscht. Das lässt sich nicht rückgängig machen. Dein Konto bei OpenAI und deine Bilder bleiben."
            + (projects.Count == 0 ? "" : $"\n\nDiese Projekte nutzen danach „{rest.Find(rest.Default)!.Name}“ und beginnen dort ein neues Gespräch: {string.Join(", ", projects)}");
        if (MessageBox.Show(this, text, Title, MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        var cancel = NewWork();
        ShowPage("BridgeOne", ShowMain, "Konto wird entfernt …");
        try
        {
            await using var codex = await CodexClient.StartAsync(account: login.Id);
            await codex.Request("account/logout", null, 20);
        }
        catch (Exception e) when (e is CodexError or BridgeException) { } // Die Anmeldung verschwindet gleich mit dem Ordner
        try { Projects.Drop(login.Id, rest.Default); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowMain(); Warn("Das Konto konnte nicht entfernt werden:\n" + e.Message); return; }
        if (Change(rest with { Items = [.. rest.Items.Where(i => i.Id != login.Id)] })) { states.Remove(login.Id); DeleteFiles(login.Id); }
        if (!cancel.IsCancellationRequested) ShowMain();
    }

    void DeleteFiles(string id)
    {
        try { Accounts.DeleteHome(id); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Warn("Einige Dateien des Kontos sind noch in Benutzung und konnten nicht gelöscht werden:\n" + Accounts.Home(id)); }
    }

    // ---------- Projekte ----------

    void ShowProjects()
    {
        NewWork();
        List<(string Name, string Account)> all;
        try { all = Projects.All(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Warn(e.Message); return; }
        string NameOf(string id) => accounts.Find(id)?.Name ?? "Konto fehlt";
        if (all.Count == 0)
            ShowPage("BridgeOne", ShowMain, "Projekte", Ui.Panel(Ui.Text("Noch keine Projekte. Sobald Claude in einem Projekt mit ChatGPT spricht, steht es hier.")));
        else
            ShowPage("BridgeOne", ShowMain, "Projekte", Ui.Group(all.Select(p => (UIElement)Ui.Row(null, p.Name, () => ShowProject(p.Name, p.Account), NameOf(p.Account))), 14),
                Ui.Note(accounts.Items.Count == 1 ? "Mit einem zweiten ChatGPT-Konto kannst du hier wählen, welches Projekt welches nutzt."
                    : $"Neue Projekte beginnen mit „{NameOf(accounts.Default)}“."));
    }

    void ShowProject(string name, string current) => ShowPage("Projekte", ShowProjects, name, Ui.Section("ChatGPT-Konto"),
        Ui.Group(accounts.Items.Select(login => (UIElement)Ui.Row(null, login.Name, () =>
        {
            try { Projects.SetAccount(name, login.Id); ShowProject(name, login.Id); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Warn(e.Message); }
        }, below: Ui.Text(Describe(login), 12.5, Ui.Soft), check: login.Id == current))),
        Ui.Note("Jedes Konto hat sein eigenes Gespräch. Wechselst du, kennt ChatGPT dort nichts aus dem bisherigen. Wechselst du zurück, geht das alte weiter."));

    /// <summary>Prüft im Hintergrund alle Konten: Gilt die Anmeldung noch, und wie viel Kontingent ist übrig?</summary>
    async Task CheckAccounts()
    {
        if (checking) return;
        checking = true;
        try
        {
            foreach (var id in accounts.Items.Select(i => i.Id).ToList())
            {
                State state;
                Account? found = null;
                try
                {
                    await using var codex = await CodexClient.StartAsync(account: id);
                    found = await ChatGpt.ReadAccount(codex);
                    List<UsageWindow> usage = [];
                    if (found is not null)
                        try { usage = await ChatGpt.ReadUsage(codex); }
                        catch (Exception e) when (e is CodexError or BridgeException) { } // nur Anzeige
                    state = new State(found is null ? "Nicht angemeldet. Bitte neu anmelden." : null, usage);
                }
                catch (Exception e) { state = new State(Friendly(e), []); }
                if (accounts.Find(id) is not { } login) continue; // inzwischen entfernt
                states[id] = state;
                if (found is not null && (login.Email != found.Email || login.Plan != found.Plan)) Change(accounts.With(login with { Email = found.Email, Plan = found.Plan }));
                if (onMain) ShowMain();
            }
        }
        finally { checking = false; }
    }

    bool checking;

    static UIElement Space(double height) => new Border { Height = height };

    public static void BringExistingToFront()
    {
        var window = FindWindow(null, "BridgeOne");
        if (window == 0) return;
        ShowWindow(window, 9);
        SetForegroundWindow(window);
    }

    [StructLayout(LayoutKind.Sequential)] struct Margins { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(nint window, ref Margins margins);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string? cls, string title);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);
}
