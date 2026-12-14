using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DroidLink;

public static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 20,
        AllowDuplicateProperties = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    public static string Encode<T>(T value, bool pretty = false) => JsonSerializer.Serialize(value, pretty ? new(Json) { WriteIndented = true } : Json);
    public static T Read<T>(string text) => JsonSerializer.Deserialize<T>(text, Json) ?? throw new LinkException("Empty JSON.");
}
public sealed record Step(string Op, string? Target = null, string? Value = null, int[]? Points = null,
    int Ms = 0, string? When = null, int Retries = 0, bool ContinueOnError = false)
{
    public static readonly string[] Operations = ["open", "close", "inspect", "screenshot", "tap", "swipe", "text", "back", "assert", "wait", "diagnose"];
    public static bool ValidSelector(string? s) => s is { Length: > 0 and <= 240 } &&
        Regex.IsMatch(s, @"\A(id|label|text):[^\p{C}]+\z");
    static Element[] Candidates(IEnumerable<Element> nodes, string selector)
    {
        var s = selector.Split(':', 2);
        return nodes.Where(n => (s[0] == "id" ? n.Id : s[0] == "text" ? n.Text : n.Label) == s[1]).Take(2).ToArray();
    }
    public static Element? Find(IEnumerable<Element> nodes, string selector)
    {
        if (!ValidSelector(selector))
            throw new LinkException("Use id:, label: or text: followed by an exact value.");
        var matches = Candidates(nodes, selector);
        return matches.Length > 1 ? throw new LinkException("Ambiguous selector. Choose a unique label or ID.") : matches.SingleOrDefault();
    }
    public static string? Prefer(IEnumerable<Element> nodes, Element e)
    {
        foreach (var s in new[] { "id:" + e.Id, "label:" + e.Label, "text:" + e.Text })
        {
            if (ValidSelector(s) && !s.AsSpan(s.IndexOf(':') + 1).IsWhiteSpace()
                && Candidates(nodes, s) is [var match] && match == e)
                return s;
        }
        return null;
    }
    // Require one strict chain of clickable rectangles, from outermost to innermost.
    // UI traversal order does not tell us which of two overlapping siblings is in front.
    static Element? Innermost(IReadOnlyList<Element> nodes, double x, double y)
    {
        var hits = nodes.Where(n => n.Clickable && n.Left <= x && x < n.Right && n.Top <= y && y < n.Bottom)
            .OrderBy(n => n.Left).ThenBy(n => n.Top).ThenByDescending(n => n.Right).ThenByDescending(n => n.Bottom);
        Element? outer = null;
        foreach (var n in hits)
        {
            if (outer != null && (n.Top < outer.Top || n.Right > outer.Right || n.Bottom > outer.Bottom ||
                (n.Left, n.Top, n.Right, n.Bottom) == (outer.Left, outer.Top, outer.Right, outer.Bottom)))
                return null;
            outer = n;
        }
        return outer;
    }
    // A selector dispatches the element's center, which need not be the point the user touched.
    static bool ClearCenter(IReadOnlyList<Element> nodes, Element e) =>
        e.Clickable && Innermost(nodes, e.X, e.Y) == e;
    public static string? PreferTap(IReadOnlyList<Element> nodes, Element e) =>
        ClearCenter(nodes, e) ? Prefer(nodes, e) : null;
    public static string? PreferTap(IReadOnlyList<Element> nodes, double x, double y) =>
        Innermost(nodes, x, y) is { } hit ? PreferTap(nodes, hit) : null;
    public static Element FindTap(IReadOnlyList<Element> nodes, string selector)
    {
        var e = Find(nodes, selector) ?? throw new LinkException("Target absent.");
        if (!e.Clickable)
            throw new LinkException("Element is not clickable.");
        if (!ClearCenter(nodes, e))
            throw new LinkException("Tap center is ambiguous. Inspect the screen again.");
        return e;
    }
    public void Validate()
    {
        bool valid = Operations.Contains(Op) && Retries is >= 0 and <= 3 &&
            (Retries == 0 || Op is "inspect" or "assert" or "screenshot" or "diagnose") &&
            (When == null || ValidSelector(When)) &&
            (Value == null || Op is "text" or "assert") && (Target == null || ValidSelector(Target) && Op is "assert" or "tap" or "text") &&
            (Points == null || Points.All(p => p is >= 0 and <= 16384) && Op is "tap" or "swipe") &&
            (Ms == 0 || Op is "wait" or "swipe") &&
            Op switch
            {
                "tap" => Target != null ? Points == null : Points?.Length == 2,
                "swipe" => Points?.Length == 4 && Ms is >= 50 and <= 3000,
                "text" => Value != null && Regex.IsMatch(Value, @"\A[A-Za-z0-9 ._@+-]{1,120}\z"),
                "assert" => Target != null && (Value == null || Value.Length <= 240 && Regex.IsMatch(Value, @"\A[^\p{C}]+\z")),
                "wait" => Ms is >= 1 and <= 30000,
                _ => true
            };
        if (!valid)
            throw new LinkException("Invalid step. Check operation, selector, text, delay and retry limits.");
    }
    public bool Matches(IEnumerable<Element> nodes) =>
        Op == "assert" && Find(nodes, Target!) is { } el && (Value == null || Value == el.Text);
    public string Summary() => Op + " " + (Target ?? Value ?? (Points == null ? "" : string.Join(", ", Points)))
        + (Target != null && Value != null ? " = " + Value : "") + (Ms > 0 ? $"  {Ms} ms" : "");
    public override string ToString() => Summary() + (When != null ? "  if " + When : "") + (Retries > 0 ? $"  ×{Retries + 1}" : "") + (ContinueOnError ? "  →" : "");
}
public sealed record Flow(int Version, string Name, string App, List<Step> Steps)
{
    public Flow Validate()
    {
        if (Version != 1 || Name == null || !Regex.IsMatch(Name, @"\A[^\p{C}]{1,80}\z") || !Phone.ValidApp(App) ||
            Steps is not { Count: > 0 and <= 100 } || Steps.Any(s => s == null))
            throw new LinkException("Invalid workflow version, name, package or size.");
        foreach (var s in Steps)
            s.Validate();
        if (Steps.Sum(x => x.Ms) > 180000)
            throw new LinkException("Combined delays exceed three minutes.");
        return this;
    }
    public static Flow Load(string path)
    {
        if (new FileInfo(path).Length > 128 * 1024)
            throw new LinkException("Workflow exceeds 128 KiB.");
        return Wire.Read<Flow>(File.ReadAllText(path, Encoding.UTF8)).Validate();
    }
    public void Save(string path) => File.WriteAllText(path, Wire.Encode(Validate(), true));
}
public sealed record Outcome(string Message, List<Element>? Nodes = null, byte[]? Image = null, string? Diagnostic = null, bool Skipped = false);
public sealed record TestStep(int Number, string Op, string Status, int Attempts, long ElapsedMs, string Detail, string? Artifact);
public sealed record TestReport(string Name, string App, DateTimeOffset Started, List<TestStep> Steps)
{
    public bool Passed => Steps.Count > 0 && Steps.All(x => x.Status is "passed" or "skipped") && Steps.Any(x => x.Status == "passed");

    public static TestReport Load(string path)
    {
        if (new FileInfo(path).Length > 512 * 1024)
            throw new LinkException("Report exceeds 512 KiB.");
        var report = Wire.Read<TestReport>(File.ReadAllText(path, Encoding.UTF8));
        report.Validate();
        return report;
    }
    internal void Validate()
    {
        if (Name is not { Length: > 0 and <= 80 } || !Phone.ValidApp(App) ||
            Started == default || Steps is not { Count: > 0 and <= 100 })
            throw new LinkException("Invalid report header.");
        int next = 1;
        foreach (var step in Steps)
        {
            if (step == null || step.Number != next++ || !Step.Operations.Contains(step.Op)
                || step.Status is not ("passed" or "failed" or "stopped" or "skipped")
                || step.Attempts is < 1 or > 4 || step.ElapsedMs < 0 || step.Detail is not { Length: <= 4096 }
                || (step.Artifact != null && step.Artifact != $"step-{step.Number:00}.png"
                    && step.Artifact != $"step-{step.Number:00}.txt"))
                throw new LinkException("Invalid step in report.");
        }
    }
}
