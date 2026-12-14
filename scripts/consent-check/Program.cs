using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using DroidLink;
using DroidLink.Desktop;

// Run only against the existing offline Counter responder, a fresh Debug profile and a private pipe.
static class Program
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Package = "org.example.counter.droidlinktest";
    static readonly Type WindowType = typeof(MainWindow);

    static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        Console.WriteLine("PASS  " + description);
    }

    static IEnumerable<T> Children<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T t) yield return t;
            foreach (var nested in Children<T>(child)) yield return nested;
        }
    }

    static async Task Until(Func<bool> ready)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        while (!ready()) await Task.Delay(25, limit.Token);
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args is not ["--verify", "emulator-0000", var output] || !Path.IsPathFullyQualified(output))
            throw new ArgumentException("Supply an isolated, absolute verification directory.");
        string profile = Path.Combine(output, "profile");
        var home = WindowType.GetField("Home", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
        Check(Equals(home, profile) && !Directory.Exists(output), "New isolated Debug profile");
        Directory.CreateDirectory(profile);
        string fixture = Path.GetFullPath("src/Tests/bin/Debug/net10.0/DroidLink.Tests.exe");
        Check(File.Exists(fixture), "Local test apphost available");
        // No StartupUri and no Show(): MainWindow.Loaded must never start the real desktop broker or ADB.
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try
            {
                var apk = Path.Combine(output, "fixture.apk");
                using (var zip = ZipFile.Open(apk, ZipArchiveMode.Create))
                using (var writer = new StreamWriter(zip.CreateEntry("assets/droidlink-test-v1.json").Open()))
                    writer.Write("""{"version":1,"app":"org.example.counter.droidlinktest","states":["empty","added","cleared"],"actions":["increment","reset"]}""");
                var plan = await TestAppPlan.Read(apk, Package, await Phone.Digest(apk));
                Environment.SetEnvironmentVariable("DROIDLINK_TEST_COUNTER_HASH", plan.Sha256);
                var phone = await new Adb(fixture).Select("emulator-5780");
                foreach (bool de in new[] { false, true })
                {
                    File.WriteAllText(Path.Combine(profile, "settings.json"), Wire.Encode(new { german = de, light = de, adbPath = fixture }));
                    await TestWindow(phone, plan, de, profile);
                }
                app.Shutdown(0);
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(1); }
        };
        return app.Run();
    }

    static async Task TestWindow(Phone phone, TestAppPlan plan, bool de, string profile)
    {
        Console.WriteLine(de ? "German" : "English");
        var window = new MainWindow();
        void Set(string key, object value) => WindowType.GetField(key, Private)!.SetValue(window, value);
        object? Call(string name, params object?[] args) => WindowType.GetMethod(name, Private)!.Invoke(window, args);
        Session? Current() => (Session?)WindowType.GetField("session", Private)!.GetValue(window);
        var body = (ContentControl)window.FindName("Body");
        var status = (TextBlock)window.FindName("Status");
        TextBlock Text(string id) => Children<TextBlock>(body).Single(t => AutomationProperties.GetAutomationId(t) == id);
        bool Visible(string value) => Children<TextBlock>(body).Any(t => t.Text.Contains(value));
        void Click(string name) => ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void View() => Call("Navigate", "autonomy");
        void Start()
        {
            Call("Start", Package, Step.Operations, false, false, null);
            View();
        }
        Set("phone", phone);
        Set("apps", new[] { Package });
        var host = new Broker.Server(Guid.NewGuid());
        Set("broker", host);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var listener = host.Listen((peer, request, token) => (Task<Reply>)Call("OnRequest", request, token, peer)!, timeout.Token);
        using var owner = host.CreateClient();
        using var other = host.CreateClient();
        try
        {
            Start();
            var response = await owner.Ask(new("devices"), timeout.Token);
            var connection = host.Find(response.Error!.Split(' ')[^1])!;
            var pairing = Children<TextBox>(body).Single(t => t.MaxLength == 14);
            var planOption = Children<CheckBox>(body).Single(t =>
                t.Content is TextBlock txt && txt.Text.Contains(de ? "meine eigene" : "I own"));
            Check(((FrameworkElement)pairing.Parent).Visibility == Visibility.Collapsed && planOption.IsChecked != true,
                "Connection status is hidden before opt-in");
            planOption.IsChecked = true;
            var state = Text("PlanConnectionStatus");
            Check(state.Text.Contains(de ? "Kein Testplan" : "No plan") &&
                AutomationProperties.GetLiveSetting(state) == AutomationLiveSetting.Polite, "Not approved by default");
            pairing.Text = "UNKNOWN";
            Children<CheckBox>(body).Single(t => t.Content is TextBlock txt &&
                txt.Text.Contains(de ? "private Daten" : "private data")).IsChecked = true;
            Children<Button>(body).Single(b => Equals(b.Content, de ? "Grenzen prüfen" : "Review limits"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(state.Text.Contains(de ? "Keine passende" : "No matching") && status.Text.Contains("devices") &&
                Current()?.Autonomy == null, "Unknown connection fails before opening a file picker");
            using (var temporary = host.CreateClient())
            {
                var ready = await temporary.Ask(new("devices"), timeout.Token);
                pairing.Text = ready.Error!.Split(' ')[^1];
                Check(state.Text.Contains(de ? "Verbindung gefunden" : "Connection found"), "Live match visible before review");
            }
            await Until(() => state.Text.Contains(de ? "Keine passende" : "No matching"));
            Check(Current()?.Autonomy == null, "Closing a candidate before review clears its live match");
            pairing.Text = connection.Label;
            Check(state.Text.Contains(de ? "noch nicht" : "not approved") &&
                (await owner.Ask(new("apps"), timeout.Token)).Error != null, "Matching connection is not approval");

            Task<AutonomyGrant> Prepare() => AutonomyGrant.PrepareTestApp(phone, plan, 1, 5, connection, timeout.Token);
            var review = (Task<bool>)Call("ReviewAutonomy", Current(), await Prepare(), timeout.Token)!;
            var detail = ((TextBlock)window.FindName("Detail")).Text;
            var allow = (Button)window.FindName("Allow");
            Check(detail.Contains(connection.Label) && detail.Contains(plan.Sha256) && detail.Contains(plan.Summary)
                && detail.Contains(de ? "5 Schritte" : "5 steps") && Equals(allow.Content, de ? "Plan freigeben" : "Approve plan"),
                "Plan-specific review contains the connection, limits, digest and ordered steps");
            Click("Deny");
            Check(!await review && Equals(allow.Content, de ? "Einmal erlauben" : "Allow once") && Current()?.Autonomy == null,
                "Deny leaves the test off and restores ordinary approval wording");

            // Seed a separate synthetic session, not the rejected review. Never click through consent.
            await (Task)Call("ActivateAutonomy", Current(), await Prepare(), null)!;
            var expiry = Text("PlanExpiry");
            var before = expiry.Text;
            Check(Visible(de ? "TESTPLAN FREIGEGEBEN" : "PLAN APPROVED") && Visible(connection.Label)
                && Visible("0 / 5") && before.Contains(de ? "endet um" : "expires at"), "Approved scope, budget and expiry visible");
            Check((await other.Ask(new("apps"), timeout.Token)).Error != null && Current() is { Active: true, Used: 0 },
                "Another connection denied without spending a step");
            string Clock(string text) => System.Text.RegularExpressions.Regex.Match(text, @"\d\d:\d\d").Value;
            await Until(() => Clock(expiry.Text) != Clock(before) && expiry.Text.Contains(de ? "abgewiesen" : "denied"));
            Check((await owner.Ask(new("apps"), timeout.Token)).Result != null, "Denial notice does not revoke the selected connection");
            Click("Emergency");
            Check(Current() == null && Text("PlanEnded").Text.Contains(de ? "Von dir" : "Stopped by you") &&
                !Visible(connection.Label) && !Visible(Package),
                "Stop immediately locks and removes the previous client and app");
            Start();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(Current() is { Active: true, Autonomy: null } && (await owner.Ask(new("apps"), timeout.Token)).Error != null,
                "Stale callbacks cannot end or delegate a newer local session");

            async Task Bind(TimeSpan lifetime)
            {
                var grant = await Prepare();
                Current()?.Stop();
                var scope = new Session(phone, Package, grant.Operations, lifetime, autonomy: grant);
                Set("session", scope);
                Set("agents", true);
                Call("WatchPlan", scope);
                View();
            }
            await Bind(TimeSpan.FromSeconds(1));
            await Until(() => Current() == null);
            Check(Text("PlanEnded").Text.Contains(de ? "abgelaufen" : "expired"), "Expiry visible without device refresh");
            await Bind(TimeSpan.FromMinutes(1));
            var invalid = await owner.Ask(new("act", plan.Steps[1]), timeout.Token);
            Check(invalid.Error != null && Current() == null && Text("PlanEnded").Text.Contains(de ? "vorzeitig" : "early"),
                "Out-of-order request ends the plan without claiming success");
            await Bind(TimeSpan.FromMinutes(1));
            owner.Dispose();
            await Until(() => Current() == null);
            View();
            Check(Text("PlanEnded").Text.Contains(de ? "MCP-Verbindung getrennt" : "MCP connection closed") &&
                !Visible(connection.Label), "Client disconnect remains visible after navigation");
            var classify = WindowType.GetMethod("PlanResult", BindingFlags.Static | BindingFlags.NonPublic)!;
            string Result(Reply reply) => classify.Invoke(null, [plan, plan.Steps.Count, new Request("act", plan.Steps[^1]), reply])!.ToString()!;
            Check(Result(new(Error: "Stopped")) == "Early" && Result(new(new Outcome("Unclear"), "Stopped")) == "Early" &&
                Result(new(new Outcome("Verified"))) == "Completed",
                "Spent budget alone is not proof of completion (synthetic final replies)");
            var log = File.ReadAllText(Path.Combine(profile, "activity.jsonl"));
            Check(!log.Contains(connection.Label) && !log.Contains(Package) && !window.IsLoaded,
                "No app or connection details written to activity; no live window");
        }
        finally
        {
            timeout.Cancel();
            try { await listener; } catch (OperationCanceledException) { }
            window.Close();
        }
    }
}
