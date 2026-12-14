using DroidLink;

internal static class SelectorChecks
{
    const string Id = "org.droidlink.demo:id/continue";
    const string Target = "id:" + Id;

    static string Button(string id, string text, string bounds) =>
        $"""<node package="{Phone.Demo}" resource-id="{id}" text="{text}" content-desc="{text}" clickable="true" bounds="{bounds}"/>""";
    static string View(params string[] nodes) => "<?xml version=\"1.0\"?><hierarchy>" + string.Concat(nodes) + "</hierarchy>";

    public static async Task Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var big = Button(Id, "Continue", "[0,0][100,80]");
        var small = Button("child", "Small", "[40,30][60,50]");
        var tree = Phone.ParseUi(View(big, small), Phone.Demo);
        var parent = tree[0];
        var child = tree[1];
        check(Step.PreferTap(tree, 5, 5) == null && Step.PreferTap(tree, parent) == null,
            "do not record or offer a parent whose center would activate a child");
        reject(() => Step.FindTap(tree, Target), "block a parent tap with an occupied center during replay");
        check(Step.PreferTap(tree, 40, 30) == "id:child" && Step.FindTap(tree, "id:child") == child,
            "nested child is still selectable at its left and top edges");
        var crossing = parent with { Left = 5, Right = 110, Id = "crossing" };
        check(Step.PreferTap([parent, child, crossing], 45, 35) == null
            && Step.PreferTap([crossing, parent, child], 45, 35) == null, "overlapping ancestors cannot establish a click hierarchy");
        var corner = Phone.ParseUi(View(big, Button("inner", "Test", "[0,0][20,20]")), Phone.Demo);
        check(Step.PreferTap(corner, 0, 0) == "id:inner" && Step.PreferTap(corner, 20, 20) == Target,
            "nested rectangles sharing an origin have distinct edges");
        var other = parent with { Left = 120, Right = 220, X = 170, Label = "Cancel", Text = "Cancel" };
        reject(() => Step.FindTap([parent, other], Target), "replay stops if a saved ID becomes ambiguous");
        reject(() => Step.FindTap([parent with { Id = "different" }], Target), "replay never substitutes the same text for a vanished ID");
        check(Step.PreferTap([other, parent], 5, 5) == "label:Continue", "prefer unique content description over text for a shared ID");
        check(Step.PreferTap([parent, other with { Label = parent.Label }], 5, 5) == "text:Continue",
            "fall back to exact text only when ID and label are duplicated");
        check(Step.PreferTap([parent with { Id = " ", Label = "\t", Text = "  " }], 5, 5) == null,
            "never record empty or whitespace-only identifiers");
        check(Step.Prefer([other], parent) == null, "do not reuse a stale node's ID on a different element");
        reject(() => Step.FindTap([parent with { Clickable = false }], Target), "never resolve an unclickable target");
        reject(() => Step.FindTap([parent with { Label = "Weiter", Text = "Weiter" }], "label:Continue"),
            "do not guess a translated label");
        check(Step.FindTap([parent], "label:Continue") == parent, "an older exact label still works when an ID becomes available");

        await Replay(check, View(big, Button("cancel", "Cancel", "[120,0][220,80]")));
    }

    // Only the test apphost is launched. The synthetic window and the trace live in a fresh test directory.
    const string Mode = "DROIDLINK_TEST_SELECTOR_FIXTURE";
    static string Folder(string token) => Path.Combine(Path.GetTempPath(), "droidlink-selectors-" + token);
    public static bool Respond(string[] args)
    {
        if (Environment.GetEnvironmentVariable(Mode) is not { } token || !Guid.TryParseExact(token, "N", out _))
            return false;
        var folder = Folder(token);
        switch (args)
        {
            case ["devices", "-l"]:
                Console.WriteLine("fixture device model:Fixture transport_id:9");
                break;
            case ["-t", "9", "get-serialno"]:
                Console.WriteLine("fixture");
                break;
            case ["-t", "9", "shell", "dumpsys", "window"]:
                Console.WriteLine($"mCurrentFocus=Window{{abc u0 {Phone.Demo}/.Lab}}");
                break;
            case ["-t", "9", "shell", "pm", "list", "packages", "-3", "--user", "current", Phone.Demo]:
                Console.WriteLine("package:" + Phone.Demo);
                break;
            case ["-t", "9", "exec-out", "uiautomator", "dump", "/dev/tty"]:
                Console.OpenStandardOutput().Write(File.ReadAllBytes(Path.Combine(folder, "tree.xml")));
                break;
            case ["-t", "9", "shell", "input", "tap", var x, var y] when int.TryParse(x, out _) && int.TryParse(y, out _):
                File.AppendAllText(Path.Combine(folder, "trace.txt"), $"{x},{y}\n");
                break;
            default:
                Environment.ExitCode = 2;
                break;
        }
        return true;
    }

    static async Task Replay(Action<bool, string> check, string initial)
    {
        var host = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "DroidLink.Tests.exe" : "DroidLink.Tests");
        var token = Guid.NewGuid().ToString("N");
        var folder = Folder(token);
        var previous = Environment.GetEnvironmentVariable(Mode);
        Directory.CreateDirectory(folder);
        try
        {
            Environment.SetEnvironmentVariable(Mode, token);
            var view = Path.Combine(folder, "tree.xml");
            var trace = Path.Combine(folder, "trace.txt");
            var path = Path.Combine(folder, "flow.json");
            File.WriteAllText(view, initial);
            var phone = await new Adb(host).Select("fixture");
            int approvals = 0;
            using var session = new Session(phone, Phone.Demo, ["tap"], TimeSpan.FromMinutes(2),
                (source, step, _) =>
                {
                    approvals++;
                    return Task.FromResult(source == Origin.Workflow && step == new Step("tap", Target));
                });
            var nodes = (await session.Execute(new("inspect"), Origin.Manual)).Nodes!;
            var tap = new Step("tap", Step.PreferTap(nodes, 5, 5));
            new Flow(1, "Selector", Phone.Demo, [tap]).Save(path);
            var saved = Flow.Load(path);
            check(saved.Steps.Single() == new Step("tap", Target), "save only the stable ID, without stale coordinates or localized text");

            var moved = Button(Id, "Weiter", "[120,100][220,180]");
            var cancel = Button("cancel", "Zurück", "[0,0][100,80]");
            File.WriteAllText(view, View(cancel, moved));
            var result = await session.Run(saved, Path.Combine(folder, "moved"));
            check(result.Passed && approvals == 1 && File.ReadAllText(trace) == "170,140\n",
                "workflow replay uses the new center after a reorder, move and language change");
            File.WriteAllText(view, View(cancel, moved, Button("overlay", "Other", "[155,120][260,160]")));
            var blocked = await session.Run(saved, Path.Combine(folder, "blocked"));
            check(!blocked.Passed && approvals == 2 && blocked.Steps.Single().Detail.Contains("ambiguous", StringComparison.Ordinal)
                && File.ReadAllText(trace) == "170,140\n", "a new overlap blocks workflow replay without another input");
        }
        finally
        {
            Environment.SetEnvironmentVariable(Mode, previous);
            Directory.Delete(folder, true);
        }
    }
}
