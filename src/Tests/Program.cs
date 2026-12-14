using DroidLink;
using System.Text.Json;

if (await ClientConsentChecks.Respond(args)) return;
if (WirelessChecks.Respond(args)) return;
if (SelectorChecks.Respond(args)) return;

int count = 0;
void Check(bool ok, string label)
{
    if (!ok)
        throw new Exception(label);
    Console.WriteLine($"PASS  {label}");
    count++;
}
void Reject(Action action, string label)
{
    try
    {
        action();
    }
    catch (Exception e) when (e is LinkException or JsonException or System.Xml.XmlException) { Check(true, label); return; }
    throw new Exception("Allowed " + label);
}
Check(Phone.ValidApp(Phone.Demo), "allow lab");
foreach (var p in new[] { "com.android.settings", "android", "com.android.systemui", "a.b;ls", "a.b\n", "x.y $(pwd)", "org.droidlink.mobile", "com.google.android.gms" })
    Check(!Phone.ValidApp(p), "reject package " + p.Trim());
Check(Adb.PrivateEndpoint("192.168.10.1:41410"), "LAN pair");
foreach (var addr in new[] { "127.0.0.1:1234", "1.2.3.4:9876", "10.0.0.1:22", "lan.test:4321", "10.0.0.1:5000;ls" })
    Check(!Adb.PrivateEndpoint(addr), "reject " + addr);
const string focus = "mCurrentFocus=Window{f0c u0 org.droidlink.demo/.Lab}";
Check(Phone.Focus(focus) == Phone.Demo, "foreground");
Check(Phone.Focus(focus + "\nmShowingLockscreen=true") == "", "lock screen");
Check(Phone.Focus(focus + "\n" + focus) == "", "multi-display ambiguity");
Check(Adb.ParseDevices("List of devices attached\nabc unauthorized transport_id:5\nemulator-5554 device model:Pixel_5 transport_id:7").Count == 2, "device states");
var previous = new Device("usb42", "device", "Lab", "5");
var returned = previous with { Transport = "12" };
Check(Adb.ReturningDevice(previous, [returned]) == returned, "reselect same USB transport after reconnect");
Check(Adb.ReturningDevice(previous, [returned, previous]) == null, "reject ambiguous reconnect");
Check(Adb.ReturningDevice(previous, [returned with { Model = "Other" }]) == null, "reject changed model");
Check(Adb.ReturningDevice(previous, [returned with { State = "unauthorized" }]) == null, "no unauthorized reconnect");
var lan = previous with { Serial = "10.1.1.2:38999" };
Check(Adb.ReturningDevice(lan, [lan]) == null, "never trust a returning LAN address");
await WirelessChecks.Run(Check);
var xml = """<?xml version="1.0"?><hierarchy><node package="org.droidlink.demo" bounds="[4,6][8,10]" text="ok" content-desc="target"/><node package="org.droidlink.demo" password="true" bounds="[1,1][3,3]"/><node package="com.android.systemui" bounds="[1,1][3,3]"/></hierarchy>""";
var els = Phone.ParseUi(xml, Phone.Demo);
Check(els.Count == 1 && els[0].X == 6 && els[0].Y == 8, "filter foreign nodes and passwords");
Check(Step.Prefer(els, els[0]) == "label:target", "prefer semantic selector");
Reject(() => Step.Find([els[0], els[0]], "text:ok"), "ambiguous target");
var button = els[0] with { Id = "org.droidlink.demo:id/continue", Clickable = true };
var parent = button with { Id = "parent", Left = 0, Top = 0, Right = 20, Bottom = 20 };
var overlapping = button with { Id = "overlap", Left = 5, Top = 4, Right = 18, Bottom = 18 };
Check(Step.PreferTap([parent, button], 6, 8) == "id:" + button.Id
    && Step.PreferTap([button, parent], 6, 8) == "id:" + button.Id, "record nested tap with stable ID regardless of traversal order");
Check(Step.PreferTap([button with { Text = "Weiter" }, parent], 6, 8) == "id:" + button.Id, "record the same ID after localization");
Check(Step.PreferTap([button, overlapping], 6, 8) == null, "never guess between partially overlapping tap targets");
Check(Step.PreferTap([button, button with { Id = "other" }], 6, 8) == null
    && Step.PreferTap([button, button], 6, 8) == null, "never guess between equal tap targets");
Check(Step.PreferTap([button, button with { Left = 18, Right = 20 }], 6, 8) == null, "never record a selector duplicated outside the tap region");
Check(Step.PreferTap([button], button.Right, button.Bottom) == null, "exclude right and bottom edges from the tap region");
await SelectorChecks.Run(Check, Reject);
Reject(() => Phone.ParseUi(xml.Replace("<hierarchy>", "<!DOCTYPE test><hierarchy>"), Phone.Demo), "prohibit DTD");
foreach (var s in new Step[]{new("shell"),new("tap"),new("tap",Points:[-1,2]),new("tap","id:x",Points:[0,1]),
    new("text",Value:"hello;ls"),new("text",Value:"%s"),new("tap","label:x",Retries:1),new("wait",Ms:30001),new("inspect",When:"x")})
    Reject(s.Validate, "reject " + s.Summary());
Reject(() => Wire.Read<Step>("""{"op":"inspect","op":"close"}"""), "duplicate JSON");
Reject(() => Wire.Read<Step>("""{"op":"inspect","extra":false}"""), "unknown JSON");
Check(!Session.LabSafe(new("tap", "label:crash")) && !Session.LabSafe(new("tap", Points: [1, 2])) && !Session.LabSafe(new("screenshot")), "Lab capability boundary");
Check(new RunSchedule(2, 4, 10).MinimumDuration() == TimeSpan.FromSeconds(150), "finite series minimum duration");
Check(new Step("assert", "label:target", "ok").Matches(els)
    && !new Step("assert", "label:target", "OK").Matches(els), "assert exact text on a unique selector");
Reject(() => new Step("assert", "label:target", "a\nb").Validate(), "control characters in expected text");
Reject(() => Phone.ParseUi(xml, Phone.Demo, restricted: true), "unexpected protected UI");
const string pinned = AutonomyGrant.RegistrationHash;
var mission = new AutonomyGrant(Phone.Demo, pinned.ToLowerInvariant(), 2, 4, true, true, true);
Check(mission.Registration && mission.Operations.Count == 5 && mission.Markers.Count == 4, "bounded offline profile");
mission.Authorize(new("open"), 0);
mission.Authorize(new("text", "label:alias", "Nova42"), 1);
mission.Authorize(new("assert", "label:status", "Registration passed"), 2);
mission.Authorize(new("assert", "text:Registration passed"), 3);
Reject(() => mission.Authorize(new("inspect"), 4), "action limit");
foreach (var s in new Step[]{new("open"), new("tap", "label:crash"),new("tap",Points:[5,9]),new("screenshot"),
    new("diagnose"), new("close"), new("back"), new("text",Value:"Personal"),new("text","label:status","Milo8"),
    new("assert","text:Unknown"), new("assert","label:status","Unknown"),new("inspect",Retries:1),
    new("inspect",When:"label:alias"), new("inspect",ContinueOnError:true)})
    Reject(() => mission.Authorize(s, 1), "deny out-of-scope " + s.Op);
foreach (var (time, limit) in new[] { (0, 1), (11, 1), (2, 0), (1, 41) })
    Reject(() => new AutonomyGrant(Phone.Demo, pinned, time, limit, true, true, true), "invalid grant bounds");
Reject(() => new AutonomyGrant(Phone.Demo, pinned, 2, 10, true, false, true), "typing without tap capability");
Reject(() => new AutonomyGrant(Phone.Demo, new string('A', 64), 1, 4, true, true, true), "wrong APK cannot obtain writes");
var readOnly = new AutonomyGrant("dev.sample", pinned, 1, 10, false, false, false, ["id:dev.sample:id/ready"]);
var filtered = readOnly.Review([els[0] with { Id = "dev.sample:id/ready" }]).Single();
Check(filtered.Id == "dev.sample:id/ready" && filtered.Text == "" && filtered.Label == "" && filtered.Class == ""
    && filtered.X == 0 && !filtered.Clickable, "custom apps disclose marker presence only");
Reject(() => readOnly.Review(els), "unknown marker state");
Reject(() => readOnly.Authorize(new("tap", "id:dev.sample:id/ready"), 0), "custom app input");
Reject(() => readOnly.Authorize(new("assert", "id:dev.sample:id/ready", "ok"), 0), "custom app text probe");
foreach (var selector in new[] { "label:arbitrary", "text:content", "id:dev.other:id/test", "label:droidlink.test.", "id:dev.sample:id/" })
    Reject(() => new AutonomyGrant("dev.sample", pinned, 1, 1, false, false, false, [selector]), "invalid marker");
await TestAppChecks.Run(Check, Reject);
if (args is ["--test-plan", var qaSerial, var qaApk]) await TestAppChecks.Emulator(qaSerial, qaApk, Check);
Element[] form = [
    els[0] with { Label = "alias", Class = "android.widget.EditText", Clickable = true, Text = "Milo8" },
    els[0] with { Label = "register", Class = "android.widget.Button", Clickable = true, Text = "Register" },
    els[0] with { Label = "reset", Class = "android.widget.Button", Clickable = true, Text = "Reset test" },
    els[0] with { Label = "status", Class = "android.widget.TextView", Text = "Registration passed" }
];
Check(mission.Review(form).Count == 4, "known test screen");
Reject(() => mission.Review(form[1..]), "missing registration control");
Reject(() => mission.Review([.. form, form[1]]), "ambiguous registration control");
Reject(() => mission.Review([.. form, els[0] with { Clickable = true }]), "unexpected clickable element");
Reject(() => mission.Review([form[0] with { Text = "Unknown" }, .. form[1..]]), "unexpected alias");
Reject(() => mission.Review([.. form[..3], form[3] with { Text = "Unknown" }]), "unexpected app state");
foreach (var schedule in new RunSchedule[] { new(-1), new(15), new(1, 0), new(0, 11, 3), new(0, 2, 0), new(1, 2, 301), new(0, 1, 9) })
    Reject(() => schedule.MinimumDuration(), "invalid schedule " + schedule);
await ScheduleChecks.Run(Check, Reject);
var sample = new TestReport("Sample", Phone.Demo, DateTimeOffset.UtcNow, [new(1, "assert", "passed", 1, 80, "Found", null)]);
var temporary = Path.GetTempFileName();
try
{
    File.WriteAllText(temporary, Wire.Encode(sample));
    Check(TestReport.Load(temporary).Passed, "read report");
    foreach (var invalid in new TestStep[] {
        sample.Steps[0] with { Artifact = "../secrets.txt" }, sample.Steps[0] with { Number = 3 },
        sample.Steps[0] with { ElapsedMs = -1 }, sample.Steps[0] with { Status = "success" } })
    {
        File.WriteAllText(temporary, Wire.Encode(sample with
        {
            Steps = [invalid]
        }));
        Reject(() => TestReport.Load(temporary), "reject malformed report");
    }
}
finally { File.Delete(temporary); }
ReportComparisonChecks.Run(Check, Reject);
ReportMatrixChecks.Run(Check, Reject);
foreach (var path in Directory.GetFiles("community", "*.json"))
{
    var flow = Flow.Load(path);
    Check(Wire.Encode(Wire.Read<Flow>(Wire.Encode(flow))) == Wire.Encode(flow), "roundtrip " + flow.Name);
    Reject(() => (flow with { Version = 2 }).Validate(), "version guard");
}
Console.WriteLine($"{count} checks passed");
if (args is ["--tools", var archive, var output])
{
    var verified = await PlatformTools.Import(archive, output);
    Check(File.Exists(verified), "import reviewed SDK archive");
    try
    {
        await PlatformTools.Import("README.md", output);
        throw new Exception("Untrusted archive accepted");
    }
    catch (DeniedException) { Check(true, "deny unknown SDK archive before extraction"); }
}
if (args is ["--emulator", var serial, var apk, var folder]) await DeviceChecks.Run(serial, apk, folder);
