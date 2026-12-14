using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DroidLink;
using DroidLink.Desktop;

static partial class Program
{
    static void DeviceViews(MainWindow window, Action<int> arrange, bool de,
        Func<Control, FocusNavigationDirection, Control, bool> goesTo)
    {
        const BindingFlags local = BindingFlags.Instance | BindingFlags.NonPublic;
        var shell = (FrameworkElement)window.Content;
        var body = (ContentControl)window.FindName("Body");
        var stop = (Button)window.FindName("Emergency");
        var nav = (StackPanel)window.FindName("Nav");
        var foot = (StackPanel)window.FindName("FootNav");
        FieldInfo Field(string name) => typeof(MainWindow).GetField(name, local)!;
        var adb = (Adb)Field("adb").GetValue(window)!;
        Check(adb.Executable == (string)typeof(MainWindow).GetField("SettingsFile",
            BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!, "Device fixture has a non-executable ADB placeholder");
        string L(string en, string german) => de ? german : en;
        static AutomationPeer Peer(UIElement element) => UIElementAutomationPeer.CreatePeerForElement(element)!;
        ScrollViewer Open(StackPanel menu, string name)
        {
            var button = menu.Children.OfType<Button>().Single(b => AutomationProperties.GetName(b) == name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            arrange(960);
            return (ScrollViewer)body.Content;
        }

        Button Named(DependencyObject page, string name) =>
            Descendants(page).OfType<Button>().Single(b => Peer(b).GetName() == name);
        bool ClearCaption(Button button)
        {
            if (button.Content is not TextBlock text || text.TextWrapping != TextWrapping.Wrap ||
                Peer(button).GetName() != text.Text || LayoutInformation.GetLayoutClip(text) != null) return false;
            var bounds = text.TransformToAncestor(button).TransformBounds(new Rect(text.RenderSize));
            return bounds.Width > 0 && bounds.Height > 0 &&
                bounds.Left >= button.Padding.Left - 1 && bounds.Right <= button.ActualWidth - button.Padding.Right + 1 &&
                bounds.Top >= button.Padding.Top - 1 && bounds.Bottom <= button.ActualHeight - button.Padding.Bottom + 1;
        }
        void Layout(ScrollViewer view, string title, params Button[] captions)
        {
            var fonts = Descendants(view).OfType<FrameworkElement>()
                .Where(e => e is Control or TextBlock)
                .ToDictionary(e => e, e => (double)e.GetValue(Control.FontSizeProperty));
            // Exercise a change in DPI on the same visual tree and return it to its original scale.
            foreach (double dpi in new[] { 1.0, 1.25, 1.5, 2.0, 1.0 })
            {
                VisualTreeHelper.SetRootDpi(shell, new DpiScale(dpi, dpi));
                foreach (double text in new[] { 1.5, 2.0 })
                {
                    foreach (var (element, size) in fonts) element.SetCurrentValue(Control.FontSizeProperty, size * text);
                    arrange(960);
                    Check(VisualTreeHelper.GetDpi(view).DpiScaleX == dpi && view.ScrollableWidth == 0 &&
                        captions.All(b => b.FontSize == fonts[b] * text && ClearCaption(b)),
                        $"DPI {dpi * 100:0}%, {title}: {text * 100:0}% text without clipped actions");
                }
            }
            foreach (var (element, size) in fonts) element.SetCurrentValue(Control.FontSizeProperty, size);
            arrange(1230);
        }

        string getTools = L("1   Get Platform Tools", "1   Platform Tools laden");
        string selectAdb = L("Already installed? Select adb.exe", "Schon installiert? adb.exe wählen");
        string devicesPage = L("Devices", "Geräte");
        string settingsPage = L("Settings", "Einstellungen");
        string selectedState = L("Selected", "Ausgewählt");
        string otherState = L("Not selected", "Nicht ausgewählt");
        var settings = Open(foot, settingsPage);
        Check(Peer(Named(settings, "English")).GetItemStatus() == (de ? otherState : selectedState) &&
            Peer(Named(settings, "Deutsch")).GetItemStatus() == (de ? selectedState : otherState) &&
            Peer(Named(settings, L("Dark", "Dunkel"))).GetItemStatus() == (de ? otherState : selectedState) &&
            Peer(Named(settings, L("Light", "Hell"))).GetItemStatus() == (de ? selectedState : otherState),
            "Settings exposes selected and unselected language and theme without relying on color");
        Layout(settings, "Settings", Named(settings, getTools), Named(settings, selectAdb));

        // No Platform Tools: render the real onboarding actions, but never invoke them.
        Field("adb").SetValue(window, null);
        var empty = Open(nav, devicesPage);
        Check(goesTo(stop, FocusNavigationDirection.Next, Named(empty, getTools)),
            "Devices without ADB starts with a keyboard-reachable setup action");
        Layout(empty, "Devices without ADB", Named(empty, getTools), Named(empty, selectAdb));

        // Set view-model fields only. No selection, grant, refresh or Android call is performed.
        var selected = new Device("fixture-A", "device", "Fixture phone", "101");
        Device[] devices =
        [
            selected,
            new("fixture-B", "device", selected.Model, "102"),
            new("fixture-C", "unauthorized", "Pending", "103"),
            new("fixture-D", "offline", "Offline", "104"),
            new("fixture-E", "device", "Invalid transport", "0"),
            new("fixture._adb-tls-connect._tcp", "unauthorized", "Pending Wi-Fi", "105")
        ];
        Field("adb").SetValue(window, adb);
        Field("devices").SetValue(window, devices);
        Field("phone").SetValue(window, Activator.CreateInstance(typeof(Phone), local, null, [adb, selected], null));
        Field("info").SetValue(window, new Info(selected.Model, "14", "34", "1080×1920", "50%"));
        Field("apps").SetValue(window, new[] { "org.example.notes", "org.example.mail", "org.example.reader" });
        Field("selectedApp").SetValue(window, "org.example.mail");
        var active = Open(nav, devicesPage);
        var rows = Descendants(active).OfType<Button>().Where(b => b.Content is DockPanel).ToArray();
        string[] states =
        [
            selectedState, L("Ready", "Bereit"),
            L("Allow USB debugging on the device", "USB-Debugging auf dem Gerät erlauben"),
            L("Offline • reconnect", "Offline • neu verbinden"),
            L("Unclear connection • refresh", "Verbindung unklar • aktualisieren"),
            L("Check wireless approval on Android", "WLAN-Freigabe auf Android prüfen")
        ];
        Check(rows.Length == devices.Length && rows.Select((row, i) =>
            Peer(row).GetName() == $"{devices[i].Model} · {devices[i].Serial}" && Peer(row).GetItemStatus() == states[i] &&
            Peer(row).IsEnabled() == (i < 2)).All(ok => ok), "UI Automation distinguishes identical models and blocked states");
        Check(goesTo(stop, FocusNavigationDirection.Next, rows[0]) &&
            goesTo(rows[0], FocusNavigationDirection.Next, rows[1]) &&
            goesTo(rows[1], FocusNavigationDirection.Next, Named(active, L("Setup guide", "Einrichtung"))),
            "Tab skips unauthorized, offline and ambiguous devices");
        var search = Descendants(active).OfType<TextBox>().Single();
        var apps = Descendants(active).OfType<ListBox>().Single();
        bool Labeled(Control control, string name)
        {
            var peer = Peer(control);
            if (peer.GetName() != name || AutomationProperties.GetLabeledBy(control) is not TextBlock label) return false;
            var caption = Peer(label);
            return peer.GetLabeledBy() == caption && caption.GetName() == name;
        }
        Check(Labeled(search, L("Search installed user apps by package", "Installierte Nutzer-Apps nach Paket durchsuchen")) &&
            Labeled(apps, L("Choose one app", "Eine App auswählen")), "Search and app list use their visible labels");
        var start = Named(active, L("Start local session", "Lokale Sitzung starten"));
        Layout(active, "Devices with apps", start);
        Check(apps.ItemContainerGenerator.ContainerFromItem("org.example.mail") is ListBoxItem { IsSelected: true } item &&
            goesTo(search, FocusNavigationDirection.Next, item) && goesTo(item, FocusNavigationDirection.Next, start) &&
            goesTo(start, FocusNavigationDirection.Previous, item), "Selected app and keyboard order survive DPI changes");
        search.Text = "READER";
        arrange(960);
        Check(apps.Items.Count == 1 && Equals(apps.Items[0], "org.example.reader") && Field("session").GetValue(window) == null,
            "Filtering the synthetic app list does not start a session");
    }
}
