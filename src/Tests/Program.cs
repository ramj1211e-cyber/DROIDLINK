using DroidLink;
using System.Text.Json;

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
var xml = """<?xml version="1.0"?><hierarchy><node package="org.droidlink.demo" bounds="[4,6][8,10]" text="ok" content-desc="target"/><node package="org.droidlink.demo" password="true" bounds="[1,1][3,3]"/><node package="com.android.systemui" bounds="[1,1][3,3]"/></hierarchy>""";
var els = Phone.ParseUi(xml, Phone.Demo);
Check(els.Count == 1 && els[0].X == 6 && els[0].Y == 8, "filter foreign nodes and passwords");
Check(Step.Prefer(els, els[0]) == "label:target", "prefer semantic selector");
Reject(() => Step.Find([els[0], els[0]], "text:ok"), "ambiguous target");
Reject(() => Phone.ParseUi(xml.Replace("<hierarchy>", "<!DOCTYPE test><hierarchy>"), Phone.Demo), "prohibit DTD");
foreach (var s in new Step[]{new("shell"),new("tap"),new("tap",Points:[-1,2]),new("tap","id:x",Points:[0,1]),
    new("text",Value:"hello;ls"),new("text",Value:"%s"),new("tap","label:x",Retries:1),new("wait",Ms:30001),new("inspect",When:"x")})
    Reject(s.Validate, "reject " + s.Summary());
Reject(() => Wire.Read<Step>("""{"op":"inspect","op":"close"}"""), "duplicate JSON");
Reject(() => Wire.Read<Step>("""{"op":"inspect","extra":false}"""), "unknown JSON");
Check(!Session.LabSafe(new("tap", "label:crash")) && !Session.LabSafe(new("tap", Points: [1, 2])) && !Session.LabSafe(new("screenshot")), "Lab capability boundary");
foreach (var path in Directory.GetFiles("community", "*.json"))
{
    var flow = Flow.Load(path);
    Check(Wire.Encode(Wire.Read<Flow>(Wire.Encode(flow))) == Wire.Encode(flow), "roundtrip " + flow.Name);
    Reject(() => (flow with { Version = 2 }).Validate(), "version guard");
}
Console.WriteLine($"{count} checks passed");
if (args is ["--emulator", var serial, var apk, var folder]) await DeviceChecks.Run(serial, apk, folder);
