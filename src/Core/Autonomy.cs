using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

namespace DroidLink;

/// <summary>A bounded, local operator grant. Never constructed from a workflow or MCP arguments.</summary>
public sealed partial class AutonomyGrant
{
    // Only this reviewed binary has the registration profile. Developer test plans use a separate app-owned channel.
    public const string RegistrationHash = "725B2DF48607FE6EACF29347A58F4681C7C7DA95FC0BCDB39F5A053128B075A3";
    static readonly string[] Form = ["label:alias", "label:register", "label:reset", "label:status"];
    static readonly string[] Results = ["Ready for input", "Use 3 to 24 letters or digits", "Registration passed"];
    static readonly string[] Aliases = ["Nova42", "Orbit17", "Milo8", "Quill24"];
    public string App { get; }
    public string Sha256 { get; }
    public bool Registration { get; }
    public int Minutes { get; }
    public int Maximum { get; }
    public ReadOnlyCollection<string> Operations { get; }
    public ReadOnlyCollection<string> Markers { get; }
    public string Mission => TestPlan != null ? "Developer test plan" : Registration ? "Offline registration" : "Check approved test markers";
    public static string TestNames => string.Join(", ", Aliases);

    public AutonomyGrant(string app, string sha256, int minutes, int maximum, bool open, bool tap, bool type,
        IEnumerable<string>? markers = null)
    {
        if (!Phone.ValidApp(app) || !Regex.IsMatch(sha256, @"\A[A-Fa-f0-9]{64}\z")
            || minutes is < 1 or > 10 || maximum is < 1 or > 40)
            throw new DeniedException("Use one test APK, 1–10 minutes and 1–40 actions.");
        App = app;
        Sha256 = sha256.ToUpperInvariant();
        Minutes = minutes;
        Maximum = maximum;
        Registration = app == Phone.Demo && Sha256 == RegistrationHash;
        List<string> operations = ["inspect", "assert"];
        if (Registration)
        {
            if (open) operations.Add("open");
            if (tap) operations.Add("tap");
            if (type && tap) operations.Add("text");
            if (type && !tap) throw new DeniedException("Test input requires the alias control.");
            Markers = Array.AsReadOnly(Form);
        }
        else
        {
            if (open || tap || type)
                throw new DeniedException("This APK supports read-only marker checks.");
            var approved = markers?.Distinct(StringComparer.Ordinal).ToArray() ?? [];
            if (approved.Length is < 1 or > 12 || approved.Any(s => !Step.ValidSelector(s) ||
                !Regex.IsMatch(s, @"\A(?:id:" + Regex.Escape(App) + @":id/|label:droidlink\.test\.)[A-Za-z0-9_][A-Za-z0-9_.-]*\z")))
                throw new DeniedException("Review 1–12 exact test IDs or label:droidlink.test. markers.");
            Markers = Array.AsReadOnly(approved);
        }
        Operations = operations.AsReadOnly();
    }

    public void Authorize(Step step, int used)
    {
        step.Validate();
        if (TestPlan != null)
        {
            TestPlan.Authorize(step, used);
            return;
        }
        if (used < 0 || used >= Maximum || !Operations.Contains(step.Op) || step.When != null ||
            step.Retries != 0 || step.ContinueOnError || step.Points != null)
            throw new DeniedException("Outside the approved test scope.");
        bool allowed = step.Op switch
        {
            "open" => used == 0,
            "tap" => step.Target is "label:alias" or "label:register" or "label:reset",
            "text" => step.Target is null or "label:alias" && Aliases.Contains(step.Value),
            "assert" => (Markers.Contains(step.Target!) || Registration && Results.Any(s => step.Target == "text:" + s))
                && (step.Value == null || Registration && step.Target == "label:status" && Results.Contains(step.Value)),
            "inspect" => true,
            _ => false
        };
        if (!allowed) throw new DeniedException("Unexpected test action.");
    }

    public List<Element> Review(IReadOnlyList<Element> tree)
    {
        var visible = new List<Element>();
        foreach (var marker in Markers)
        {
            var e = Step.Find(tree, marker);
            if (e == null)
            {
                if (Registration) throw new DeniedException("Expected test screen missing.");
                continue;
            }
            if (Registration)
            {
                bool matches = marker switch
                {
                    "label:alias" => e.Class == "android.widget.EditText" && e.Clickable &&
                        (e.Text is "" or "Test alias" || Aliases.Contains(e.Text)),
                    "label:register" => e.Class == "android.widget.Button" && e.Clickable && e.Text == "Register",
                    "label:reset" => e.Class == "android.widget.Button" && e.Clickable && e.Text == "Reset test",
                    "label:status" => e.Class == "android.widget.TextView" && Results.Contains(e.Text),
                    _ => false
                };
                if (!matches)
                    throw new DeniedException("Unexpected registration state.");
                visible.Add(e);
            }
            else
            {
                // A custom app can disclose only the presence of pre-approved markers, never its raw tree.
                visible.Add(new(marker.StartsWith("id:", StringComparison.Ordinal) ? marker[3..] : "",
                    marker.StartsWith("label:", StringComparison.Ordinal) ? marker[6..] : "",
                    "", "", false, false, 0, 0, 0, 0, 0, 0));
            }
        }
        if (visible.Count == 0) throw new DeniedException("No approved marker is visible.");
        if (Registration && tree.Any(e => e.Clickable && e.Label is not ("register" or "reset" or "alias" or "crash")))
            throw new DeniedException("Unexpected interactive element.");
        return visible;
    }
}
