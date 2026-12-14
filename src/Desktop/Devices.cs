using System.Windows.Automation;
using System.Windows.Automation.Peers;

namespace DroidLink.Desktop;

public partial class MainWindow
{
    string[] apps = [];
    async Task Choose(Device d)
    {
        reconnect = null;
        Revoke();
        phone = null;
        info = null;
        apps = [];
        selectedApp = "";
        var ct = actions.Token;
        var p = await adb!.Select(d.Serial, ct);
        if (p.Device != d)
            throw new LinkException(L("Device changed. Select again.", "Gerät geändert. Erneut auswählen."));
        var data = await p.Details(ct);
        var packages = await p.Apps(ct);
        ct.ThrowIfCancellationRequested();
        phone = p;
        wirelessRecovery = false;
        info = data;
        apps = packages;
        selectedApp = apps.Contains(Phone.Demo) ? Phone.Demo : "";
        Navigate("devices");
        Notify(L("Select an app and start a session.", "Eine App auswählen und Sitzung starten."));
    }
    void Start(string target, string[] permissions, bool agent, bool install = false, string? mobile = null)
    {
        if (!apps.Contains(target))
            throw new LinkException(L("Choose an installed app.", "Eine installierte App wählen."));
        var p = Target;
        Revoke();
        selectedApp = target;
        mobileNonce = mobile ?? "";
        session = new Session(p, target, permissions, TimeSpan.FromMinutes(mobile == null ? 15 : 10), Approve, Log,
            mobile: mobile == null ? null : ct => p.MobileActive(mobile, ct));
        agents = agent;
        allowInstall = agent && install;
        UpdateBadge();
        Log(new(DateTimeOffset.Now, agent ? Origin.Agent : Origin.Manual, "session", "granted"));
    }
    Button WrappingButton(string name, Action click, bool primary = false)
    {
        var button = Btn(name, click, primary);
        button.Content = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        AutomationProperties.SetName(button, name);
        return button;
    }
    UIElement DevicesView()
    {
        var list = Stack(Kicker("01    /    " + L("CONNECTIONS", "VERBINDUNGEN")), H(L("Your devices", "Deine Geräte")));
        if (wirelessRecovery)
            list.Children.Add(Stack(H(L("Wi-Fi session ended", "WLAN-Sitzung beendet")),
                Note(L("If your device is missing, check its current IP and port and reconnect in Setup. Verify the device, select it and start a new session.",
                    "Gerät fehlt? Aktuelle IP und Port prüfen und in der Einrichtung erneut verbinden. Gerät prüfen, auswählen und eine neue Sitzung starten."))));
        if (adb == null || devices.Count == 0)
        {
            list.Children.Add(Note(adb == null ? L("Connect Android with Google's free Platform Tools.", "Für die Verbindung werden die kostenlosen Platform Tools von Google benötigt.") :
                L("Connect a USB cable and allow debugging, or pair on your private Wi-Fi.", "USB-Kabel verbinden und Debugging erlauben oder im privaten WLAN koppeln.")));
            if (adb == null) list.Children.Add(AdbSetup());
        }
        foreach (var d in devices)
        {
            var active = d == phone?.Device;
            var ready = Adb.ReadyDevice(d.Serial, devices) == d;
            var state = d.State switch
            {
                "device" when !ready => L("Unclear connection • refresh", "Verbindung unklar • aktualisieren"),
                "device" => active ? L("Selected", "Ausgewählt") : L("Ready", "Bereit"),
                "unauthorized" when Adb.IsWireless(d.Serial) => L("Check wireless approval on Android", "WLAN-Freigabe auf Android prüfen"),
                "unauthorized" => L("Allow USB debugging on the device", "USB-Debugging auf dem Gerät erlauben"),
                _ => L("Offline • reconnect", "Offline • neu verbinden")
            };
            var b = Do(d.Model, () => Choose(d));
            b.IsEnabled = ready;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.Background = B(active ? "Tint" : "Paper");
            b.Margin = new(0, 0, 0, 10);
            var row = new DockPanel();
            var icon = Txt("\uE8EA", 25, active ? "Accent" : "Muted");
            icon.FontFamily = new("Segoe MDL2 Assets");
            icon.Width = 41;
            row.Children.Add(icon);
            row.Children.Add(Stack(Txt(d.Model, 16, "Ink", true), Txt($"{state}  ·  {d.Serial}", 12, active ? "Accent" : "Muted")));
            b.Content = row;
            AutomationProperties.SetName(b, $"{d.Model} · {d.Serial}");
            AutomationProperties.SetItemStatus(b, state);
            list.Children.Add(b);
        }
        list.Children.Add(Row(Btn(L("Setup guide", "Einrichtung"), () => Navigate("guide"), devices.Count == 0), Do(L("Refresh", "Aktualisieren"), Refresh)));
        var details = info == null ? Card(H(L("Connect your first device", "Gerät verbinden")),
            Note(L("1   Enable developer options on Android.\n2   Turn on USB debugging.\n3   Accept this computer, then select your device.",
                   "1   Entwickleroptionen auf Android aktivieren.\n2   USB-Debugging einschalten.\n3   Computer bestätigen, dann Gerät auswählen.")),
            Btn(L("Open setup guide", "Einrichtung öffnen"), () => Navigate("guide"), true)) :
            Card(Kicker(L("DEVICE DETAILS", "GERÄTEDETAILS")), H(info.Model), Note($"Android {info.Android}   ·   API {info.Api}   ·   {info.Battery}\n{info.Size}"),
                Row(Btn(L("Install APK", "APK installieren"), () => Navigate("lab")), Do(L("Reload apps", "Apps neu laden"), () => Choose(Target.Device))));
        var right = Stack();
        if (phone != null)
        {
            var appLabel = H(L("Choose one app", "Eine App auswählen"));
            var searchLabel = Note(L("Search installed user apps by package", "Installierte Nutzer-Apps nach Paket durchsuchen"));
            var filter = Input();
            var choices = List(238);
            AutomationProperties.SetLabeledBy(filter, searchLabel);
            AutomationProperties.SetName(filter, searchLabel.Text);
            AutomationProperties.SetLabeledBy(choices, appLabel);
            AutomationProperties.SetName(choices, appLabel.Text);
            choices.ItemsSource = apps;
            choices.SelectedItem = selectedApp;
            filter.TextChanged += (_, _) => choices.ItemsSource = apps.Where(p => p.Contains(filter.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
            choices.Loaded += (_, _) => { if (choices.SelectedItem != null) choices.ScrollIntoView(choices.SelectedItem); };
            right.Children.Add(Card(Kicker("02    /    " + L("APP SCOPE", "APP-FREIGABE")), appLabel, searchLabel, filter, choices,
                WrappingButton(L("Start local session", "Lokale Sitzung starten"), () =>
                {
                    if (choices.SelectedItem is not string chosen)
                        throw new LinkException(L("Select an app.", "Eine App auswählen."));
                    Start(chosen, Step.Operations, false);
                    Navigate("control");
                }, true)));
        }
        else
            right.Children.Add(details);
        right.Children.Add(Card(Kicker(L("PRIVACY", "DATENSCHUTZ")), H(L("You stay in control", "Du behältst die Kontrolle")),
            Note(L("Sessions expire after 15 minutes. Agent access starts off. Press Esc in this window to stop all actions.",
                   "Sitzungen laufen nach 15 Minuten ab. Agentenzugriff ist zunächst aus. Esc in diesem Fenster stoppt alle Aktionen."))));
        return Scroll(Split(phone == null ? Stack(Card(list)) : Stack(Card(list), details), right, 1.08));
    }
    UIElement Guide()
    {
        TextBlock Section(string title)
        {
            var heading = H(title);
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
            return heading;
        }
        Label Field(Control input, string id, string caption, string help)
        {
            var name = caption.Replace("_", "");
            var mnemonic = new AccessText { Text = caption, TextWrapping = TextWrapping.Wrap };
            var label = new Label
            {
                Content = mnemonic,
                Target = input, Foreground = B("Ink"), Padding = new(0, 0, 0, 2)
            };
            AutomationProperties.SetName(label, name);
            AutomationProperties.SetName(input, name);
            AutomationProperties.SetLabeledBy(input, label);
            AutomationProperties.SetAutomationId(input, id);
            AutomationProperties.SetHelpText(input, help);
            input.ToolTip = help;
            input.BorderBrush = B("Muted");
            input.IsKeyboardFocusWithinChanged += (_, _) => input.BorderBrush = B(input.IsKeyboardFocusWithin ? "Accent" : "Muted");
            return label;
        }

        var pair = Input();
        var code = new PasswordBox
        {
            Padding = new(10, 8, 10, 8), MaxLength = 6, Margin = new(0, 3, 0, 12),
            Background = B("Paper"), Foreground = B("Ink"), CaretBrush = B("Accent")
        };
        var endpoint = Input();
        var cable = Stack(
            Card(Kicker("01   /   ANDROID"), Section(L("Unlock developer options", "Entwickleroptionen aktivieren")),
                Note(L("Open Settings → About phone. Tap Build number seven times. On Samsung, open Software information first. Enter your screen lock on the phone if asked.",
                    "Einstellungen → Telefoninfo öffnen. Siebenmal auf Buildnummer tippen. Bei Samsung zuerst Softwareinformationen wählen. Gerätesperre nur auf dem Telefon eingeben."))),
            Card(Kicker("02   /   USB"), Section(L("Connect by cable", "Per Kabel verbinden")),
                Note(L("Open Developer options and enable USB debugging. Connect a data cable. Check the computer fingerprint and tap Allow on Android. Reconnect if offline. On Windows, install the manufacturer's USB driver if needed.",
                    "USB-Debugging in den Entwickleroptionen einschalten. Datenkabel anschließen. Computer-Fingerabdruck prüfen und auf Android zulassen. Bei Offline erneut verbinden. Ggf. USB-Treiber des Herstellers installieren.")),
                Row(Btn(L("Devices", "Geräte"), () => Navigate("devices"), true), Btn(L("ADB settings", "ADB-Einstellungen"), () => Navigate("settings")))));
        var wireless = Card(Kicker("ANDROID 11+   /   WI-FI"), Section(L("Pair wirelessly", "Über WLAN koppeln")),
            Note(L("On the same private Wi-Fi, enable Wireless debugging. Tap Pair device with pairing code. Enter the pairing address (e.g. 192.168.1.20:37123), then the code.",
                "Im selben privaten WLAN „Debugging über WLAN“ aktivieren. „Gerät mit Kopplungscode koppeln“ wählen. Kopplungsadresse mit Port (z. B. 192.168.1.20:37123) und dann den Code eingeben.")),
            Field(pair, "Guide.PairAddress", L("Pairing _address (IP:port)", "Kopplungs_adresse (IP:Port)"),
                L("Use the address shown with the pairing code, for example 192.168.1.20:37123.",
                  "Die beim Kopplungscode angezeigte Adresse verwenden, z. B. 192.168.1.20:37123.")), pair,
            Field(code, "Guide.PairCode", L("Pairing _code (6 digits)", "Kopplungs_code (6 Ziffern)"),
                L("Enter the temporary code shown on Android, not your screen lock.",
                  "Den temporären Code von Android eingeben, nicht die Gerätesperre.")), code,
            Do(L("Pair", "Koppeln"), async () =>
            {
                var pin = code.Password;
                code.Clear();
                await RequireAdb().Pair(pair.Text.Trim(), pin, actions.Token);
                Notify(L("Paired. Use the connection port next.", "Gekoppelt. Jetzt Verbindungsport verwenden."));
            }, true),
            Note(L("Return to Wireless debugging. Copy the IP with its different connection port.", "Zurück zu WLAN-Debugging. IP mit dem abweichenden Verbindungsport übernehmen.")),
            Field(endpoint, "Guide.ConnectAddress", L("Co_nnection address (IP:port)", "Verbi_ndungsadresse (IP:Port)"),
                L("Use the connection port on the Wireless debugging page, not the pairing port.",
                  "Den Verbindungsport auf der Seite „Debugging über WLAN“ verwenden, nicht den Kopplungsport.")), endpoint,
            Do(L("Connect", "Verbinden"), async () =>
            {
                await RequireAdb().Connect(endpoint.Text.Trim(), actions.Token);
                Navigate("devices");
                await Refresh();
            }, true));

        var title = L("Enlarge this guide (135%)", "Anleitung vergrößern (135 %)");
        var zoom = Toggle(title, false);
        AutomationProperties.SetName(zoom, title);
        AutomationProperties.SetAutomationId(zoom, "Guide.Zoom");
        var layout = Split(cable, wireless, 1.05);
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        // Keep the live controls in place: reflow must not reset focus or a partially filled form.
        void Reflow(object sender, SizeChangedEventArgs e)
        {
            bool narrow = layout.ActualWidth < 720;
            Grid.SetColumnSpan(cable, narrow ? 3 : 1);
            Grid.SetColumn(wireless, narrow ? 0 : 2);
            Grid.SetColumnSpan(wireless, narrow ? 3 : 1);
            Grid.SetRow(wireless, narrow ? 1 : 0);

            // Expose the resulting scale and flow; don't announce every pixel of a resize.
            var percent = zoom.IsChecked == true ? 135 : 100;
            var state = narrow
                ? L($"Guide: {percent}%, one column.", $"Anleitung: {percent} %, eine Spalte.")
                : L($"Guide: {percent}%, two columns.", $"Anleitung: {percent} %, zwei Spalten.");
            var previous = AutomationProperties.GetItemStatus(zoom);
            if (state == previous) return;
            AutomationProperties.SetItemStatus(zoom, state);
            if (!string.IsNullOrEmpty(previous))
                UIElementAutomationPeer.FromElement(zoom)?.RaiseNotificationEvent(AutomationNotificationKind.Other,
                    AutomationNotificationProcessing.MostRecent, state, "Guide.Layout");
        }
        // A simultaneous zoom and resize can leave the unscaled grid size unchanged.
        var content = Stack(zoom, layout);
        layout.SizeChanged += Reflow;
        content.SizeChanged += Reflow;
        zoom.Checked += (_, _) => layout.LayoutTransform = new ScaleTransform(1.35, 1.35);
        zoom.Unchecked += (_, _) => layout.LayoutTransform = Transform.Identity;
        return Scroll(content);
    }
    UIElement Locked() => Scroll(Stack(Card(H(L("No active session", "Keine aktive Sitzung")), Note(L("Choose a device and app first.", "Zuerst Gerät und App wählen.")),
        Btn(L("Choose device", "Gerät auswählen"), () => Navigate("devices"), true))));
    UIElement AgentView()
    {
        var cli = Path.Combine(AppContext.BaseDirectory, "droidlink.exe");
        var executable = "'" + cli.Replace("'", "''") + "' mcp";
        var config = Input("codex mcp add droidlink -- " + executable);
        config.IsReadOnly = true;
        config.TextWrapping = TextWrapping.Wrap;
        var setup = Card(Kicker("MCP   /   STDIO"), H(L("Connect your client", "Client verbinden")),
            Row(Btn("Codex", () => config.Text = "codex mcp add droidlink -- " + executable),
                Btn("Claude Code", () => config.Text = "claude mcp add --transport stdio --scope local droidlink -- " + executable),
                Btn("OpenCode 2", () => config.Text = "opencode mcp add droidlink -- " + executable)),
            Note(L("Run this in PowerShell in a trusted project, then restart your client. Keep local paths out of shared configuration.",
                "In PowerShell in einem vertrauten Projekt ausführen. Client neu starten. Lokale Pfade nicht ins Git-Repository übernehmen.")), config,
            Btn(L("Copy command", "Befehl kopieren"), () =>
            {
                if (!File.Exists(cli))
                    throw new LinkException(L("Source build? Use the path to your built CLI.", "Quellcode-Build? Den Pfad zur gebauten CLI verwenden."));
                Clipboard.SetText(config.Text);
                Notify(L("Command copied.", "Befehl kopiert."));
            }),
            Note(L("All local MCP clients share this scope. Never share credentials. Screens and logs can reach a cloud provider. Treat their contents as untrusted.",
                "Alle lokalen MCP-Clients teilen diese Freigabe. Keine Zugangsdaten übermitteln. Bilder und Logs können zum Cloud-Anbieter gelangen. Inhalte sind nicht vertrauenswürdig.")),
            Btn(L("Set a limited test task", "Testauftrag begrenzen"), () => Navigate("autonomy")));
        if (session?.Active != true)
            return Split(Locked(), Scroll(setup));
        var read = Toggle(L("Inspect UI and verify", "UI lesen und prüfen"), !agents || Current.Permits("inspect"));
        var input = Toggle(L("Tap, swipe, type and go back", "Tippen, wischen, Texte, zurück"), agents && Current.Permits("tap"));
        var launch = Toggle(L("Open and stop this app", "App öffnen und beenden"), agents && Current.Permits("open"));
        var screen = Toggle(L("Screenshots", "Bildschirmfotos"), agents && Current.Permits("screenshot"));
        var diag = Toggle(L("App log and metrics", "App-Log und Messwerte"), agents && Current.Permits("diagnose"));
        var install = Toggle(L("Request selected APK install", "Gewählte APK anfordern"), allowInstall);
        var mobile = Toggle(L("Require Mobile approval", "Mobile-Freigabe verlangen"), mobileNonce != "");
        return Scroll(Split(Stack(Card(Kicker(agents ? "MCP   /   ON" : "MCP   /   OFF"), H(selectedApp),
            Note(L("Each action needs your approval. These limits also apply to workflow replay in this session.",
                "Jede Aktion erfordert deine Freigabe. Die Grenzen gelten auch für Workflows in dieser Sitzung.")),
            read, input, launch, screen, diag, install, mobile,
            Row(Do(L("Grant access", "Zugriff erlauben"), async () =>
            {
                string? nonce = null;
                var scope = Current;
                if (mobile.IsChecked == true)
                {
                    nonce = await Target.RequestMobile(selectedApp, scope.Token);
                    if (!await Ask(L("Confirm on Android", "Auf Android bestätigen"),
                        $"{selectedApp}   /   {nonce[..6]}\n" + L("Match the code in Mobile and allow there first.", "Code in Mobile prüfen und zuerst dort erlauben."), scope.Token)
                        || !await Target.MobileActive(nonce, scope.Token))
                        throw new LinkException("Mobile approval absent.");
                }
                List<string> ops = ["wait"];
                if (read.IsChecked == true)
                    ops.AddRange(["inspect", "assert"]);
                if (input.IsChecked == true)
                    ops.AddRange(["tap", "text", "swipe", "back"]);
                if (launch.IsChecked == true)
                    ops.AddRange(["open", "close"]);
                if (screen.IsChecked == true)
                    ops.Add("screenshot");
                if (diag.IsChecked == true)
                    ops.Add("diagnose");
                scope.Token.ThrowIfCancellationRequested();
                Start(selectedApp, ops.ToArray(), true, install.IsChecked == true, nonce);
                Navigate("activity");
            }, true), Btn(L("Revoke", "Widerrufen"), () => EmergencyClick(this, new()))))), setup, 1.15));
    }
    UIElement ActivityView()
    {
        journal = List(360);
        journal.ItemsSource = history;
        return Scroll(Card(Kicker(agents ? "MCP   /   ON" : "MCP   /   OFF"), H(L("Session timeline", "Sitzungsverlauf")),
            Note(L("Newest first. Local logs contain time, source, operation and outcome. No text inputs or screenshots.",
                "Neueste zuerst. Lokal protokolliert werden Zeit, Quelle, Aktion und Ergebnis. Keine Eingaben oder Fotos.")), journal,
            Row(Btn(L("Open local folder", "Lokalen Ordner öffnen"), () => Folder(Home)), Btn(L("Permissions", "Berechtigungen"), () => Navigate("agents")))));
    }
    CheckBox ReconnectChoice()
    {
        var toggle = Toggle(L("Reconnect the same USB device or emulator", "Dasselbe USB-Gerät oder denselben Emulator wieder verbinden"), prefs.Reconnect);
        toggle.Click += (_, _) => _ = Safe(() =>
        {
            if (toggle.IsChecked != true) reconnect = null;
            SaveOptions(prefs with { Reconnect = toggle.IsChecked == true });
            return Task.CompletedTask;
        });
        return toggle;
    }
    Adb RequireAdb() => adb ?? throw new LinkException(L("Add Android Platform Tools under Devices first.",
        "Zuerst unter Geräte die Android Platform Tools hinzufügen."));
    void UseAdb(string path)
    {
        Revoke();
        reconnect = null;
        phone = null;
        info = null;
        apps = [];
        devices = [];
        deviceState = selectedApp = "";
        apk = apkHash = null;
        wirelessRecovery = false;
        SaveOptions(prefs with { AdbPath = path });
        SetupAdb();
        Navigate("devices");
        Notify(L("Platform Tools selected. Connect your device now.", "Platform Tools ausgewählt. Jetzt Gerät verbinden."));
    }

    UIElement AdbSetup() => Stack(
        Note(L($"1   Download the Windows ZIP from Google after reviewing the terms.\n2   Select the ZIP here. DROIDLINK checks version {PlatformTools.Revision} and extracts it locally.",
            $"1   Windows-ZIP nach Prüfung der Bedingungen von Google laden.\n2   ZIP hier wählen. DROIDLINK prüft Version {PlatformTools.Revision} und entpackt sie lokal.")),
        Row(WrappingButton(L("1   Get Platform Tools", "1   Platform Tools laden"), () =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://developer.android.com/tools/releases/platform-tools") { UseShellExecute = true })),
            Do(L("2   Choose ZIP", "2   ZIP wählen"), async () =>
            {
                if (Pick("Android Platform Tools|*.zip") is not { } zip) return;
                var ct = actions.Token;
                try
                {
                    var path = await PlatformTools.Import(zip, Path.Combine(Home, "tools"), ct);
                    ct.ThrowIfCancellationRequested();
                    UseAdb(path);
                    await Refresh();
                }
                catch (DeniedException)
                {
                    throw new LinkException(L("This ZIP does not match the reviewed version. For a newer Google release, verify it, extract it and select adb.exe.",
                        "Diese ZIP entspricht nicht der geprüften Version. Bei neuerer Google-Version Datei prüfen, entpacken und adb.exe wählen."));
                }
            }, true)),
        WrappingButton(L("Already installed? Select adb.exe", "Schon installiert? adb.exe wählen"), () =>
        {
            if (Pick("Android Debug Bridge|adb.exe") is { } path) UseAdb(path);
        }));
    Button AppearanceOption(string name, Action apply, bool selected)
    {
        var button = Btn(name, apply, selected);
        AutomationProperties.SetItemStatus(button, selected ? L("Selected", "Ausgewählt") : L("Not selected", "Nicht ausgewählt"));
        return button;
    }
    UIElement SettingsView() => Scroll(Split(Stack(Card(H(L("Appearance", "Darstellung")),
        Row(AppearanceOption("English", () => SaveOptions(prefs with { German = false }), !prefs.German),
            AppearanceOption("Deutsch", () => SaveOptions(prefs with { German = true }), prefs.German)),
        Row(AppearanceOption(L("Dark", "Dunkel"), () => SaveOptions(prefs with { Light = false }), !prefs.Light),
            AppearanceOption(L("Light", "Hell"), () => SaveOptions(prefs with { Light = true }), prefs.Light))),
        Card(H(L("Reconnect", "Wiederverbinden")), ReconnectChoice(),
            Note(L("Only during this launch. Sessions and permissions always end on disconnect.",
                "Nur solange DROIDLINK läuft. Jede Trennung beendet Sitzung und Freigaben."))),
        Card(H(L("Local storage", "Lokaler Speicher")), Note(Home), Btn(L("Open folder", "Ordner öffnen"), () => Folder(Home)))),
        Stack(Card(H("Android Debug Bridge"), Note(adb?.Executable ?? "ADB"),
            Note(L("Get Platform Tools from developer.android.com. Only select trusted executables.", "Platform Tools von developer.android.com laden. Nur vertraute Programme auswählen.")),
            AdbSetup()),
            Card(H("scrcpy"), Note(prefs.Scrcpy ?? L("Optional high-frame-rate manual display and recording.", "Optionale flüssige manuelle Anzeige und Aufnahme.")),
                Btn("scrcpy.exe …", () => { if (Pick("scrcpy|scrcpy.exe") is { } path) SaveOptions(prefs with { Scrcpy = path }); }))), 1));
}
