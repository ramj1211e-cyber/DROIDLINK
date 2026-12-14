using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DroidLink;
using DroidLink.Desktop;

static partial class Program
{
    static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        Console.WriteLine("PASS  " + description);
    }

    static void CheckNavigation(MainWindow window, ScrollViewer guide, Action<int> arrange, bool de)
    {
        var shell = (FrameworkElement)window.Content;
        var body = (ContentControl)window.FindName("Body");
        var stop = (Button)window.FindName("Emergency");
        var foot = (StackPanel)window.FindName("FootNav");
        var nav = (StackPanel)window.FindName("Nav");
        var items = Descendants(guide).ToArray();
        var zoom = items.OfType<CheckBox>().Single();
        var pair = items.OfType<TextBox>().First();
        var code = items.OfType<PasswordBox>().Single();
        var connect = items.OfType<TextBox>().Last();
        var buttons = items.OfType<Button>().ToArray();

        // Attach only the shell, not MainWindow (its Loaded handler connects to ADB).
        // WS_POPUP without WS_VISIBLE; WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW.
        using var source = new HwndSource(new HwndSourceParameters("Guide check", 1230, 640)
        {
            WindowStyle = unchecked((int)0x80000000),
            ExtendedWindowStyle = 0x08000080
        });
        IInputElement? target = null;
        shell.AddHandler(Keyboard.PreviewGotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, e) =>
        {
            // Observe WPF's actual choice but never take keyboard focus from the desktop.
            e.Handled = true;
            target = e.NewFocus;
        }), true);
        source.RootVisual = shell;
        arrange(1230);

        bool GoesTo(Control from, FocusNavigationDirection direction, Control expected)
        {
            target = null;
            from.MoveFocus(new TraversalRequest(direction));
            return target == expected;
        }
        bool PathWorks(params Control[] path)
        {
            for (int i = 1; i < path.Length; i++)
                if (!GoesTo(path[i - 1], FocusNavigationDirection.Next, path[i]) ||
                    !GoesTo(path[i], FocusNavigationDirection.Previous, path[i - 1])) return false;
            return true;
        }
        bool Shortcut(string key, Control expected)
        {
            target = null;
            AccessKeyManager.ProcessKey(source, key, false);
            return target == expected;
        }
        bool GuidePath() => PathWorks(stop, zoom, buttons[0], buttons[1], pair, code, buttons[2], connect, buttons[3]);
        bool LeavesPage(Button last) =>
            GoesTo(last, FocusNavigationDirection.Next, (Button)foot.Children[0]) &&
            GoesTo(stop, FocusNavigationDirection.Previous, nav.Children.OfType<Button>().Last());

        Check(GuidePath(), "Tab and reverse traversal between Stop and all guide controls");
        FocusManager.SetFocusedElement(window, pair);
        zoom.IsChecked = true;
        arrange(960);
        Check(FocusManager.GetFocusedElement(window) == pair && GuidePath(), "Reflow keeps logical focus and traversal order");
        Check(Shortcut("A", pair) && Shortcut("C", code) && Shortcut("N", connect),
            "WPF access keys route focus to the three inputs");
        guide.ScrollToBottom();
        arrange(960);
        Check(guide.VerticalOffset > 0 && LeavesPage(buttons[^1]), "Scrolled guide and sidebar skip invisible scrollbar buttons");
        stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        arrange(960);
        var fresh = Descendants(body).OfType<CheckBox>().Single();
        Check(body.Content != guide && fresh.IsChecked == false && PathWorks(stop, fresh) &&
            ((TextBlock)window.FindName("Status")).Text == (de ? "Gestoppt. Alle Freigaben widerrufen." : "Stopped. All grants revoked."),
            "Stop resets the guide and the next Tab reaches its new first control");
        var settingsButton = Descendants(body).OfType<Button>().Single(b =>
            Equals(b.Content, de ? "ADB-Einstellungen" : "ADB settings"));
        settingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        arrange(960);
        var settings = (ScrollViewer)body.Content;
        var actions = Descendants(settings).OfType<Button>().ToArray();
        settings.ScrollToBottom();
        arrange(960);
        Check((string)actions[0].Content == "English" && PathWorks(stop, actions[0]) &&
            settings.VerticalOffset > 0 && LeavesPage(actions[^1]), "Settings keeps keyboard entry, scrolling and exit");
        DeviceViews(window, arrange, de, GoesTo);
        Check(!window.IsLoaded && Keyboard.FocusedElement == null, "No live window or keyboard capture");
        source.RootVisual = null;
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args is not ["--verify", "emulator-0000", var output] || !Path.IsPathFullyQualified(output))
            throw new ArgumentException("Supply an isolated, absolute verification directory.");
        var profile = Path.Combine(output, "profile");
        var home = typeof(MainWindow).GetField("Home", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
        Check(Equals(home, profile) && !Directory.Exists(profile), "Fresh, isolated Debug profile");
        Directory.CreateDirectory(profile);
        var app = new App();
        app.InitializeComponent();
        // Never show the window or run its Loaded handlers: no ADB, listener or real device.
        foreach (bool de in new[] { false, true })
        {
            Console.WriteLine(de ? "German / light theme" : "English / dark theme");
            var settings = Path.Combine(profile, "settings.json");
            File.WriteAllText(settings, Wire.Encode(new { german = de, light = de, adbPath = settings }));
            var window = new MainWindow();
            typeof(MainWindow).GetMethod("Navigate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, ["guide"]);
            var guide = (ScrollViewer)((ContentControl)window.FindName("Body")).Content;
            var elements = Descendants(guide).ToArray();
            var zoom = elements.OfType<CheckBox>().Single();
            var panels = elements.OfType<Grid>().Single();
            var pair = elements.OfType<TextBox>().First();
            var pin = elements.OfType<PasswordBox>().Single();
            var connect = elements.OfType<TextBox>().Last();
            var shell = (FrameworkElement)window.Content;
            void Arrange(int width)
            {
                var size = new Size(width, 640);
                shell.Measure(size);
                shell.Arrange(new Rect(size));
                shell.UpdateLayout();
            }
            Arrange(1230);
            Check(elements.OfType<TextBlock>().Count(t => UIElementAutomationPeer.CreatePeerForElement(t)?.GetHeadingLevel() ==
                AutomationHeadingLevel.Level2) == 3, "Three setup sections exposed to UI Automation");
            void Field(Control input, string id, string name, char key)
            {
                var peer = UIElementAutomationPeer.CreatePeerForElement(input)!;
                var label = elements.OfType<Label>().Single(x => x.Target == input);
                var labelPeer = UIElementAutomationPeer.CreatePeerForElement(label)!;
                Check(input.IsTabStop && input.Focusable && peer.GetAutomationId() == "Guide." + id &&
                    peer.GetName().StartsWith(name, StringComparison.Ordinal) && peer.GetLabeledBy() == labelPeer &&
                    labelPeer.GetName() == peer.GetName() && peer.GetAccessKey() == key.ToString() &&
                    char.ToUpperInvariant(((AccessText)label.Content).AccessKey) == key &&
                    !string.IsNullOrWhiteSpace(peer.GetHelpText()), id + " has a label, access key, help and accessible name");
            }
            Field(pair, "PairAddress", de ? "Kopplungsadresse" : "Pairing address", 'A');
            Field(pin, "PairCode", de ? "Kopplungscode" : "Pairing code", 'C');
            Field(connect, "ConnectAddress", de ? "Verbindungsadresse" : "Connection address", 'N');
            Check(pin.MaxLength == 6 && UIElementAutomationPeer.CreatePeerForElement(pin)!.IsPassword(), "Code stays protected");
            var zoomPeer = UIElementAutomationPeer.CreatePeerForElement(zoom)!;
            var toggle = (IToggleProvider)zoomPeer.GetPattern(PatternInterface.Toggle)!;
            Check(zoomPeer.GetName().Contains("135") && zoom.IsTabStop && toggle.ToggleState == ToggleState.Off,
                "Enlargement has a keyboard-accessible control");
            Check(pin.Background == pair.Background && pin.Foreground == pair.Foreground && pin.CaretBrush == pair.CaretBrush,
                "Code field uses the same theme as the address fields");
            Check(Grid.GetRow(panels.Children[1]) == 0 && Grid.GetColumn(panels.Children[1]) == 2, "Wide guide uses two columns");
            pair.Text = "192.168.1.20:37123";
            Arrange(960);
            Check(Grid.GetRow(panels.Children[1]) == 1 && guide.ScrollableWidth == 0, "Compact guide stacks without zoom");
            toggle.Toggle();
            Arrange(960);
            Check(panels.LayoutTransform.Value.M11 == 1.35 && Grid.GetRow(panels.Children[1]) == 1 &&
                Grid.GetColumnSpan(panels.Children[1]) == 3 && guide.ScrollableWidth == 0 &&
                guide.ScrollableHeight > 0 && pair.ActualWidth > 200, "Enlarged narrow guide reflows vertically");
            toggle.Toggle();
            Arrange(1230);
            Check(panels.LayoutTransform.Value.IsIdentity && Grid.GetRow(panels.Children[1]) == 0 &&
                pair.Text == "192.168.1.20:37123", "Restoring the guide retains input");
            string ExpectedStatus(bool enlarged, bool narrow)
            {
                var percent = enlarged ? 135 : 100;
                if (de) return $"Anleitung: {percent} %, " + (narrow ? "eine Spalte." : "zwei Spalten.");
                return $"Guide: {percent}%, " + (narrow ? "one column." : "two columns.");
            }
            bool Fits(FrameworkElement element)
            {
                var bounds = element.TransformToAncestor(guide).TransformBounds(new Rect(element.RenderSize));
                return bounds.Width > 0 && bounds.Left >= -1 && bounds.Right <= guide.ActualWidth + 1;
            }
            foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                VisualTreeHelper.SetRootDpi(shell, new DpiScale(scale, scale));
                foreach (bool enlarged in new[] { false, true })
                {
                    if (zoom.IsChecked != enlarged) toggle.Toggle();
                    Arrange(960);
                    // Account for local scrollbar metrics and layout rounding on either side of 720 DIPs.
                    double factor = enlarged ? 1.35 : 1;
                    int boundary = (int)Math.Round(960 - guide.ViewportWidth + 720 * factor);
                    foreach (int width in new[] { boundary - 3, boundary + 3 })
                    {
                        Arrange(width);
                        bool narrow = width < boundary;
                        Check(VisualTreeHelper.GetDpi(pair).DpiScaleX == scale &&
                            panels.LayoutTransform.Value.M11 == factor && (panels.ActualWidth < 720) == narrow &&
                            Grid.GetRow(panels.Children[1]) == (narrow ? 1 : 0) &&
                            zoomPeer.GetItemStatus() == ExpectedStatus(enlarged, narrow) &&
                            guide.ScrollableWidth == 0 && elements.OfType<Control>().All(Fits),
                            $"DPI {scale * 100:0}%, zoom {factor * 100:0}%, width {width}: localized layout state and bounds");
                    }
                }
            }
            VisualTreeHelper.SetRootDpi(shell, new DpiScale(1, 1));
            toggle.Toggle();
            Arrange(1230);
            // The zoom and a simultaneous resize may produce the exact same unscaled panel size.
            Arrange(960);
            int chrome = (int)Math.Round(960 - guide.ViewportWidth);
            Arrange(chrome + 720);
            var unscaledWidth = panels.ActualWidth;
            toggle.Toggle();
            Arrange(chrome + (int)(720 * 1.35));
            Check(panels.ActualWidth == unscaledWidth && zoomPeer.GetItemStatus() == ExpectedStatus(true, false),
                "Zoom status stays current even when the unscaled panel dimensions do not change");
            // Stress local text content separately from monitor DPI and the guide's magnifier.
            foreach (var text in elements.OfType<TextBlock>()) text.FontSize *= 1.5;
            foreach (var control in elements.OfType<Control>()) control.FontSize *= 1.5;
            Arrange(960);
            Check(elements.OfType<TextBlock>().All(Fits) && elements.OfType<Control>().All(Fits) &&
                guide.ScrollableHeight > 0 && guide.ScrollableWidth == 0,
                "150% text inside the enlarged guide fits a narrow viewport");
            toggle.Toggle();
            Arrange(1230);
            CheckNavigation(window, guide, Arrange, de);
            window.Close();
        }
        app.Shutdown();
    }
}
