using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using DroidLink;
using DroidLink.Desktop;

static class Program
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
            window.Close();
        }
        app.Shutdown();
    }
}
