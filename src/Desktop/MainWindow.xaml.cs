global using System.IO;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
global using System.Windows.Input;
global using Microsoft.Win32;
using System.Windows.Threading;
using System.Globalization;
using System.Diagnostics;

namespace DroidLink.Desktop;

public partial class MainWindow : Window
{
    internal record Options(bool German = false, bool Light = false, string? AdbPath = null, string? Scrcpy = null, bool Reconnect = true);
    static readonly string Home = StorageRoot();
    static string StorageRoot()
    {
#if DEBUG
        if (Environment.GetCommandLineArgs() is [_, "--verify", var serial, var dir]
            && System.Text.RegularExpressions.Regex.IsMatch(serial, @"\Aemulator-[0-9]+\z") && Path.IsPathFullyQualified(dir))
            return Path.Combine(dir, "profile");
#endif
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DroidLink");
    }
    static readonly string SettingsFile = Path.Combine(Home, "settings.json");
    static readonly string Community = Path.Combine(AppContext.BaseDirectory, "community");
    static readonly string Library = Path.Combine(Home, "workflows");
    Options prefs;
    Adb? adb;
    Phone? phone;
    Device? reconnect;
    bool wirelessRecovery;
    Session? session;
    string selectedApp = "", page = "devices", deviceState = "", mobileNonce = "";
    Info? info;
    IReadOnlyList<Device> devices = [];
    readonly CancellationTokenSource life = new();
    readonly Broker.Server broker = new();
    CancellationTokenSource actions = new();
    readonly List<string> history = [];
    ListBox? journal;
    bool agents, scanning, busyRun;
    TaskCompletionSource<bool>? pending;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    public MainWindow()
    {
        Directory.CreateDirectory(Library);
        try
        {
            prefs = Wire.Read<Options>(File.ReadAllText(SettingsFile));
        }
        catch { prefs = new(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de"); }
        InitializeComponent();
        Theme();
        SetupAdb();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { EmergencyClick(this, new()); e.Handled = true; } };
        Closing += (_, _) => { timer.Stop(); Revoke(); life.Cancel(); };
        Loaded += async (_, _) =>
        {
            Navigate("devices");
            if (await VerificationMode())
                return;
            await Refresh();
            timer.Tick += async (_, _) => await Refresh();
            timer.Start();
            try
            {
                await broker.Listen((client, req, ct) => OnRequest(req, ct, client), life.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Notify("MCP: " + e.Message); }
        };
    }
    string L(string en, string de) => prefs.German ? de : en;
    Brush B(string key) => (Brush)Resources[key];
    void Theme()
    {
        void Color(string name, string dark, string light) => Resources[name] = (Brush)new BrushConverter().ConvertFromString(prefs.Light ? light : dark)!;
        Color("Paper", "#0D121C", "#F1F4F8");
        Color("Surface", "#151C29", "#FFFFFF");
        Color("Surface2", "#232F42", "#E9EFF6");
        Color("Line", "#2A374A", "#DCE3EB");
        Color("Ink", "#F0F5FC", "#13253B");
        Color("Muted", "#A2B0C7", "#51637B");
        Color("Accent", "#6BEBC1", "#066D5B");
        Color("Mint", "#6BEBC1", "#61E3BB");
        Color("Tint", "#143B38", "#D9F6ED");
        Color("StopBg", "#42232F", "#FFE5EA");
        Color("StopInk", "#FF94A4", "#AA2742");
        Color("Stage", "#0B1019", "#DDE6EF");
        Emergency.Content = L("■   Stop   Esc", "■   Stopp   Esc");
        Deny.Content = L("Deny", "Ablehnen");
        Allow.Content = L("Allow once", "Einmal erlauben");
    }
    void SaveOptions(Options value)
    {
        File.WriteAllText(SettingsFile, Wire.Encode(value));
        prefs = value;
        Theme();
        Navigate(page);
    }
    void SetupAdb()
    {
        try
        {
            adb = new(prefs.AdbPath);
            if (!File.Exists(adb.Executable)) adb = new();
        }
        catch (Exception) { adb = null; Notify(L("Add Android Platform Tools in Devices.", "Unter Geräte die Android Platform Tools hinzufügen.")); }
    }
    void Notify(string msg)
    {
        if (prefs.German) msg = msg switch
        {
            "Use private IPv4:port and the six-digit pairing code." => "Private IPv4-Adresse mit Port und sechsstelligen Kopplungscode eingeben.",
            "Use private IPv4:port." => "Private IPv4-Adresse mit Port eingeben.",
            "Pairing failed. Check code and pairing port." => "Kopplung fehlgeschlagen. Neuen Code und Kopplungsport prüfen.",
            "Check the connection port on the Wireless debugging page." => "Verbindungsport auf der Seite „Debugging über WLAN“ prüfen.",
            "Wi-Fi device not ready. Check the current address and port, then reconnect and select it again." =>
                "WLAN-Gerät nicht bereit. Aktuelle Adresse und Port prüfen, erneut verbinden und Gerät auswählen.",
            "Wi-Fi authorization required. Verify the computer on Android before reconnecting." =>
                "WLAN-Freigabe fehlt. Computer auf Android prüfen und anschließend erneut verbinden.",
            "Android command timed out." => "Android antwortet nicht. Gerät und Verbindung prüfen.",
            "Android command failed. Check connection, permissions and device state." => "Android-Befehl fehlgeschlagen. Verbindung, Freigaben und Gerätestatus prüfen.",
            "Device missing, unauthorized or offline. Accept USB debugging and reconnect." => "Gerät fehlt, ist gesperrt oder offline. USB-Debugging erlauben und neu verbinden.",
            "Expected element or text absent." => "Erwartetes Element oder Text fehlt.",
            "Target absent." => "Ziel fehlt.",
            "Element is not clickable." => "Element ist nicht antippbar.",
            "Ambiguous selector. Choose a unique label or ID." => "Mehrdeutiger Selektor. Eindeutige Beschriftung oder ID wählen.",
            "Tap center is ambiguous. Inspect the screen again." => "Tippziel in der Mitte nicht eindeutig. Ansicht erneut prüfen.",
            "Expected test screen missing." or "Unexpected registration state." => "Unerwartete Ansicht. Demo zurücksetzen und erneut starten.",
            "Use one test APK, 1–10 minutes and 1–40 actions." => "Eine Test-APK, 1–10 Minuten und 1–40 Aktionen angeben.",
            "Review 1–12 exact test IDs or label:droidlink.test. markers." => "1–12 genaue Test-IDs oder Merkmale mit label:droidlink.test. prüfen.",
            "Start from the unlocked launcher or approved test app." => "Auf dem entsperrten Startbildschirm oder in der freigegebenen App beginnen.",
            "Focus an approved non-password text field first." => "Zuerst ein freigegebenes Textfeld ohne Passwort antippen.",
            "Mobile approval absent." => "Mobile-Freigabe fehlt.",
            "Invalid step. Check operation, selector, text, delay and retry limits." => "Schritt ungültig. Aktion, Selektor, Text, Wartezeit und Wiederholungen prüfen.",
            _ => msg
        };
        Status.Text = msg;
        Status.ToolTip = msg;
    }
    async Task Safe(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException) { Notify(L("Stopped", "Gestoppt")); }
        catch (Exception e) { Notify(e.Message); }
    }
    void Log(Activity item)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.InvokeAsync(() => Log(item));
            return;
        }
        string line = $"{item.Time.LocalDateTime:HH:mm:ss}    {item.Source}    /    {item.Operation}    ·    {item.Status}";
        history.Insert(0, line);
        if (history.Count > 300)
            history.RemoveAt(300);
        journal?.Items.Refresh();
        var file = Path.Combine(Home, "activity.jsonl");
        try
        {
            if (File.Exists(file) && new FileInfo(file).Length > 1_000_000)
                File.Move(file, file + ".1", true);
            File.AppendAllText(file, Wire.Encode(item) + "\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notify(L("Cannot write audit log", "Protokoll nicht beschreibbar"));
        }
        if (item.Source == Origin.Agent)
        {
            Notify(line);
            UpdateBadge();
        }
    }
    async Task<bool> Ask(string question, string detail, CancellationToken ct, byte[]? image = null, string? approval = null)
    {
        if (pending != null || ct.IsCancellationRequested)
            return false;
        ReviewScroll.MaxHeight = Math.Clamp(ActualHeight - 405, 170, 490);
        ReviewImage.MaxHeight = Math.Max(105, ReviewScroll.MaxHeight - 70);
        ReviewImage.Source = image == null ? null : LoadPng(image);
        Zoom.Visibility = image == null ? Visibility.Collapsed : Visibility.Visible;
        Zoom.Content = L("Zoom in", "Vergrößern");
        ReviewScroll.ScrollToTop();
        Question.Text = question;
        if (approval != null) Allow.Content = approval;
        Detail.Text = detail;
        Shade.Visibility = Visibility.Visible;
        Body.IsEnabled = false;
        Nav.IsEnabled = FootNav.IsEnabled = false;
        var task = pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Deny.Focus();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        using var reg = timeout.Token.Register(() => task.TrySetResult(false));
        try
        {
            return await task.Task && !ct.IsCancellationRequested;
        }
        finally
        {
            Shade.Visibility = Visibility.Collapsed;
            if (approval != null) Allow.Content = L("Allow once", "Einmal erlauben");
            Detail.Text = "";
            ReviewImage.Source = null;
            Body.IsEnabled = true;
            Nav.IsEnabled = FootNav.IsEnabled = true;
            pending = null;
        }
    }
    void ZoomClick(object sender, RoutedEventArgs e)
    {
        bool enlarge = !double.IsPositiveInfinity(ReviewImage.MaxHeight);
        ReviewImage.MaxHeight = enlarge ? double.PositiveInfinity : Math.Max(105, ReviewScroll.MaxHeight - 70);
        Zoom.Content = enlarge ? L("Fit", "Einpassen") : L("Zoom in", "Vergrößern");
        ReviewScroll.ScrollToTop();
    }
    void DenyClick(object sender, RoutedEventArgs e) => pending?.TrySetResult(false);
    void AllowClick(object sender, RoutedEventArgs e) => pending?.TrySetResult(true);
    Task<bool> Approve(Origin origin, Step step, CancellationToken ct) => Ask(
        L("Allow one action?", "Eine Aktion erlauben?"),
        $"{origin}   ·   {phone?.Device.Model}\n{selectedApp}\n\n{Wire.Encode(step, true)}\n\n" +
        L("Check the phone now. UI, images and logs may reach the agent's provider. Deny unexpected requests.",
          "Jetzt das Gerät prüfen. UI, Bilder und Logs können zum KI-Anbieter gelangen. Unerwartete Anfragen ablehnen."), ct);
    async Task<Reply> OnRequest(Request req, CancellationToken ct, Broker.Connection? client = null)
    {
        if (!agents || session is not { Active: true } scope)
            return new(Error: "No active agent grant.");
        if (busyRun)
            return new(Error: "A local workflow is running.");
        var reply = await Broker.Dispatch(scope, req, ct, allowInstall ? c => InstallSelected(c, Origin.Agent) : null, client);
        ShowPlanReply(scope, client, req, reply);
        if (reply.Result is { } result && (result.Image != null || result.Diagnostic != null || result.Nodes != null && scope.Autonomy == null))
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(scope.Token, ct);
            var detail = result.Diagnostic ?? (result.Nodes != null ? Wire.Encode(result.Nodes, true) : "");
            try
            {
                if (!await Ask(L("Share this result with the agent?", "Dieses Ergebnis mit dem Agenten teilen?"),
                    L("Review the complete capture. It may reach an external provider.\n", "Aufnahme vollständig prüfen. Sie kann an einen externen Anbieter gelangen.\n") + detail,
                    timeout.Token, result.Image) || scope != session || !scope.Active)
                {
                    Log(new(DateTimeOffset.Now, Origin.Agent, "share", "denied"));
                    return new(Error: "Sharing denied.");
                }
                await scope.Revalidate(timeout.Token);
                Log(new(DateTimeOffset.Now, Origin.Agent, "share", "approved"));
            }
            catch (Exception) { return new(Error: "Sharing failed."); }
        }
        return reply;
    }
    void EmergencyClick(object sender, RoutedEventArgs e)
    {
        reconnect = null;
        Revoke(PlanEnd.Operator);
        Log(new(DateTimeOffset.Now, Origin.Manual, "session", "emergency stop"));
        Navigate(page);
        Notify(L("Stopped. All grants revoked.", "Gestoppt. Alle Freigaben widerrufen."));
    }
    void Revoke(PlanEnd reason = PlanEnd.Revoked)
    {
        var previous = session;
        agents = false;
        allowInstall = false;
        mobileNonce = "";
        recording = false;
        live = false;
        preview?.Cancel();
        if (display != null) display.Source = null;
        nodes.Clear();
        press = null;
        pending?.TrySetResult(false);
        session?.Stop();
        session = null;
        actions.Cancel();
        actions = new();
        StopMirror();
        UpdateBadge();
        RememberPlanEnd(previous, reason);
    }
    void LostConnection()
    {
        wirelessRecovery = phone != null && Adb.IsWireless(phone.Device.Serial);
        reconnect = prefs.Reconnect && !wirelessRecovery ? phone?.Device : null;
        Revoke(PlanEnd.DeviceLost);
        phone = null;
        info = null;
        apps = [];
        selectedApp = "";
        apk = apkHash = null;
        Navigate("devices");
        Notify(L("Connection lost. Access revoked.", "Verbindung verloren. Zugriff widerrufen."));
    }
    Phone Target => phone ?? throw new LinkException(L("Select a device first.", "Zuerst ein Gerät wählen."));
    Session Current => session is { Active: true } s ? s : throw new LinkException(L("Grant access in Devices first.", "Zuerst unter Geräte freigeben."));
    void UpdateBadge()
    {
        Connection.Text = phone?.Device.Model ?? L("No device selected", "Kein Gerät gewählt");
        Lamp.Fill = B(phone != null ? "Accent" : "Muted");
        SessionLabel.Text = session is { Active: true } ? (agents ? "MCP  •  " : "") + selectedApp + "   /   " + session.Expires.LocalDateTime.ToString("HH:mm") : L("Local only  •  Locked", "Nur lokal  •  Gesperrt");
        if (session is { Active: true, Autonomy: { } grant } job)
        {
            string progress = $"{job.Used} / {grant.Maximum}   ·   " +
                (grant.TestPlan == null ? L("actions", "Aktionen") : L("steps used", "Schritte genutzt"));
            if (budget != null) budget.Text = progress;
            SessionLabel.Text = "MCP   /   " + L("Autonomy", "Autonomie") + "   ·   " + progress + "   ·   " + job.Expires.LocalDateTime.ToString("HH:mm:ss");
        }
    }
    async Task Refresh()
    {
        if (scanning || life.IsCancellationRequested)
            return;
        scanning = true;
        try
        {
            if (session is { Active: false, Autonomy.TestPlan: not null } ended) FinishPlan(ended);
            else if (session?.Active == false)
            {
                var limited = session.Autonomy != null;
                Revoke();
                Navigate(page);
                if (limited) Notify(L("Autonomy ended. Review Activity for the last event.", "Autonomie beendet. Letztes Ereignis unter Aktivität prüfen."));
            }
            if (adb == null)
                return;
            var client = adb;
            var found = await client.Devices(life.Token);
            if (client != adb || life.IsCancellationRequested)
                return;
            devices = found;
            if (phone != null && Adb.ReadyDevice(phone.Device.Serial, found) != phone.Device)
                LostConnection();
            if (prefs.Reconnect && phone == null && reconnect is { } known && pending == null
                && Adb.ReturningDevice(known, found) is { } returned)
            {
                await Choose(returned);
                Notify(L("Device reconnected. Start a new session to grant access.",
                    "Gerät wieder verbunden. Für den Zugriff eine neue Sitzung starten."));
            }
            var key = Wire.Encode(devices);
            if (key != deviceState)
            {
                deviceState = key;
                if (page == "devices" && pending == null)
                    Navigate(page);
            }
            if (session is { Active: true, Autonomy: not null } guarded)
            {
                try { await guarded.CheckAutonomy(life.Token); }
                catch (Exception) when (guarded.Autonomy.TestPlan != null && !guarded.Active)
                {
                    FinishPlan(guarded, PlanEnd.Early);
                }
                catch (Exception) when (guarded == session && !guarded.Active)
                {
                    Revoke();
                    Navigate("activity");
                    Notify(L("Autonomy stopped after an unexpected device or app state.", "Autonomie wegen unerwartetem Geräte- oder App-Zustand gestoppt."));
                }
            }
            else if (session is { Active: true } active && mobileNonce != "" && phone != null &&
                !await phone.MobileActive(mobileNonce, active.Token) && active == session)
            {
                EmergencyClick(this, new());
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (phone != null) LostConnection(); Notify(ex.Message); }
        finally { scanning = false; UpdateBadge(); }
    }
    void Navigate(string target)
    {
        if (session is { Active: true, Autonomy: not null } && target is "control" or "lab" or "automate" or "agents")
        {
            target = "autonomy";
            Notify(L("Stop Autonomy before switching controls.", "Autonomie vor dem Wechsel der Steuerung stoppen."));
        }
        page = target;
        StopPlanClock();
        live = false;
        preview?.Cancel();
        journal = null;
        budget = null;
        Nav.Children.Clear();
        FootNav.Children.Clear();
        void Item(string key, string icon, string label, bool foot = false)
        {
            var glyph = Txt(icon, 17, key == page ? "Accent" : "Muted");
            glyph.FontFamily = new("Segoe MDL2 Assets");
            glyph.Width = 30;
            var name = Txt(label, 14, key == page ? "Accent" : "Ink", true);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(glyph);
            row.Children.Add(name);
            var b = Btn("", () => Navigate(key));
            b.Content = row;
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Margin = new(0, 0, 0, 4);
            b.Padding = new(13, 11, 8, 11);
            b.Background = key == page ? B("Tint") : Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetName(b, label);
            (foot ? FootNav : Nav).Children.Add(b);
            if (page == key)
                Heading.Text = label;
        }
        void Label(string value)
        {
            var t = Txt(value, 11, "Muted", true);
            t.Margin = new(14, 9, 0, 11);
            Nav.Children.Add(t);
        }
        Label(L("WORKSPACE", "ARBEITSBEREICH"));
        Item("devices", "\uE8CC", L("Devices", "Geräte"));
        Item("control", "\uE8EA", L("Live control", "Live-Steuerung"));
        Item("agents", "\uE950", L("Agents", "Agenten"));
        Item("autonomy", "\uE945", L("Autonomy", "Autonomie"));
        Item("automate", "\uE768", L("Automations", "Automationen"));
        Item("lab", "\uE943", L("Developer", "Entwicklung"));
        Item("reports", "\uE9D5", L("Reports", "Berichte"));
        Label(L("RESOURCES", "RESSOURCEN"));
        Item("community", "\uE716", "Community");
        Item("activity", "\uE81C", L("Activity", "Aktivität"));
        Item("guide", "\uE897", L("Setup guide", "Einrichtung"), true);
        Item("settings", "\uE713", L("Settings", "Einstellungen"), true);
        Overline.Text = page switch
        {
            "agents" or "autonomy" => "DROIDLINK   /   AI",
            "lab" or "reports" => "DROIDLINK   /   DEVELOPER",
            "automate" => "DROIDLINK   /   AUTOMATE",
            "community" => "DROIDLINK   /   COMMUNITY",
            _ => "DROIDLINK   /   CONTROL"
        };
        UpdateBadge();
        Body.Content = page switch
        {
            "control" => ControlView(),
            "agents" => AgentView(),
            "autonomy" => AutonomyView(),
            "guide" => Guide(),
            "settings" => SettingsView(),
            "activity" => ActivityView(),
            "automate" => FlowView(),
            "community" => LibraryView(),
            "lab" => LabView(),
            "reports" => ReportsView(),
            _ => DevicesView()
        };
    }
    TextBlock Txt(string text, double size = 14, string color = "Ink", bool bold = false) => new()
    {
        Text = text,
        Foreground = B(color),
        FontSize = size,
        TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center
    };
    TextBlock H(string s)
    {
        var t = Txt(s, 19, "Ink", true);
        t.Margin = new(0, 0, 0, 12);
        return t;
    }
    TextBlock Note(string s)
    {
        var t = Txt(s, 14, "Muted");
        t.Margin = new(0, 0, 0, 14);
        t.LineHeight = 21;
        return t;
    }
    TextBlock Kicker(string s)
    {
        var t = Txt(s, 11, "Accent", true);
        t.Margin = new(0, 0, 0, 9);
        return t;
    }
    Button Btn(string name, Action click, bool primary = false)
    {
        var b = new Button { Content = name };
        if (primary)
        {
            b.Background = B("Mint");
            b.Foreground = new SolidColorBrush(Color.FromRgb(9, 36, 50));
        }
        b.Click += (_, _) => _ = Safe(() => { click(); return Task.CompletedTask; });
        return b;
    }
    Button Do(string name, Func<Task> run, bool primary = false)
    {
        Button? b = null;
        b = Btn(name, () => _ = Safe(async () => { b!.IsEnabled = false; try { await run(); } finally { b.IsEnabled = true; } }), primary);
        return b;
    }
    static StackPanel Stack(params UIElement[] children)
    {
        var s = new StackPanel();
        foreach (var c in children)
            s.Children.Add(c);
        return s;
    }
    static WrapPanel Row(params UIElement[] children)
    {
        var s = new WrapPanel();
        foreach (var c in children)
            s.Children.Add(c);
        return s;
    }
    static ScrollViewer Scroll(UIElement child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    Border Card(params UIElement[] children) => new()
    {
        Background = B("Surface"),
        BorderBrush = B("Line"),
        BorderThickness = new(1),
        CornerRadius = new(15),
        Padding = new(20),
        Margin = new(0, 0, 0, 14),
        Child = Stack(children)
    };
    static Grid Split(UIElement first, UIElement second, double ratio = 1.38)
    {
        Grid g = new();
        g.ColumnDefinitions.Add(new()
        {
            Width = new(ratio, GridUnitType.Star)
        });
        g.ColumnDefinitions.Add(new()
        {
            Width = new(16)
        });
        g.ColumnDefinitions.Add(new()
        {
            Width = new(1, GridUnitType.Star)
        });
        Grid.SetColumn(second, 2);
        g.Children.Add(first);
        g.Children.Add(second);
        return g;
    }
    TextBox Input(string value = "", string help = "") => new() { Text = value, ToolTip = help, MinWidth = 60 };
    ListBox List(double height)
    {
        var list = new ListBox
        {
            Height = height,
            Background = B("Paper"),
            Foreground = B("Ink"),
            BorderBrush = B("Line"),
            BorderThickness = new(1),
            Padding = new(4),
            Margin = new(0, 0, 0, 12)
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        var template = new DataTemplate();
        var label = new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("."));
        label.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        template.VisualTree = label;
        list.ItemTemplate = template;
        return list;
    }
    CheckBox Toggle(string title, bool initial = false) => new() { Content = Txt(title), IsChecked = initial, Foreground = B("Ink"), Margin = new(0, 2, 0, 13) };
    static string? Pick(string filter) => new OpenFileDialog { Filter = filter } is var d && d.ShowDialog() == true ? d.FileName : null;
    static string? Save(string filter, string name) => new SaveFileDialog { Filter = filter, FileName = name } is var d && d.ShowDialog() == true ? d.FileName : null;
    static void Folder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = false });
    }
}
