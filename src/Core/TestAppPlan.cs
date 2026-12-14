using System.Collections.ObjectModel;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DroidLink;

/// <summary>A single ordered test declared by the developer in a test-only APK, never an MCP argument.</summary>
public sealed class TestAppPlan
{
    internal const string Asset = "assets/droidlink-test-v1.json";
    const string State = "label:droidlink.test.state.";
    const string Action = "label:droidlink.test.action.";
    sealed record Contract(int Version, string App, string[] States, string[] Actions);

    public string App { get; }
    public string Sha256 { get; }
    public ReadOnlyCollection<Step> Steps { get; }
    // Project only fields allowed by the MCP act schema, never workflow-only defaults or ms=0.
    public IEnumerable<object> AgentSteps => Steps.Select(s => new { s.Op, s.Target });
    public string Summary => string.Join("\n", Steps.Select((step, i) => $"{i + 1}. {step.Summary()}"));

    TestAppPlan(Contract plan, string expectedApp, string sha256)
    {
        static bool Token(string? s) => s is { Length: > 0 and <= 24 } && Regex.IsMatch(s, @"\A[a-z][a-z0-9_]*\z");
        if (plan.Version != 1 || plan.App != expectedApp || !Phone.ValidApp(expectedApp)
            || !expectedApp.EndsWith(".droidlinktest", StringComparison.Ordinal)
            || plan.Actions is not { Length: >= 1 and <= 6 } || plan.States?.Length != plan.Actions.Length + 1
            || !plan.Actions.All(Token) || !plan.States.All(Token)
            || plan.States.Distinct(StringComparer.Ordinal).Count() != plan.States.Length)
            throw new DeniedException("Use a .droidlinktest package, 1–6 named actions and distinct test states.");
        App = expectedApp;
        Sha256 = sha256;
        List<Step> steps = [new("assert", State + plan.States[0])];
        for (int i = 0; i < plan.Actions.Length; i++)
        {
            steps.Add(new("tap", Action + plan.Actions[i]));
            steps.Add(new("assert", State + plan.States[i + 1]));
        }
        Steps = steps.AsReadOnly();
    }

    /// <summary>Read just the bounded plan from the same bytes whose digest is shown to the operator.</summary>
    public static async Task<TestAppPlan> Read(string path, string expectedApp, string expectedSha256, CancellationToken ct = default)
    {
        if (!Path.IsPathFullyQualified(path) || !path.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
            throw new DeniedException("Choose a local developer test APK.");
        await using var file = File.OpenRead(path);
        if (file.Length > 64 * 1024 * 1024)
            throw new DeniedException("Test APK exceeds 64 MiB.");
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
        if (!digest.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new DeniedException("Selected test APK changed.");
        file.Position = 0;
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        var entries = zip.Entries.Where(e => e.FullName == Asset).Take(2).ToArray();
        if (entries.Length != 1 || entries[0].Length is < 2 or > 4096)
            throw new DeniedException("Missing, duplicate or oversized " + Asset + ".");
        using var stream = entries[0].Open();
        byte[] bytes = new byte[entries[0].Length];
        await stream.ReadExactlyAsync(bytes, ct);
        if (stream.ReadByte() != -1) throw new DeniedException("Invalid test plan size.");
        var text = new UTF8Encoding(false, true).GetString(bytes);
        return new TestAppPlan(Wire.Read<Contract>(text), expectedApp, digest);
    }

    public void Authorize(Step request, int used)
    {
        if ((uint)used >= Steps.Count || request != Steps[used])
            throw new DeniedException("Expected the next exact step of the reviewed test.");
    }

    public void CheckView(IReadOnlyList<Element> tree, int used)
    {
        if ((uint)used >= Steps.Count) throw new DeniedException("Test already completed.");
        int state = used - used % 2;
        if (Step.Find(tree, Steps[state].Target!) is not { Class: "android.widget.TextView", Clickable: false }
            || tree.Count(e => e.Label.StartsWith("droidlink.test.state.", StringComparison.Ordinal)) != 1
            || tree.Where(e => e.Clickable).GroupBy(e => e.Label, StringComparer.Ordinal).Any(group => group.Count() > 1)
            || tree.Any(e => e.Class.EndsWith("EditText", StringComparison.Ordinal) || e.Class.EndsWith("WebView", StringComparison.Ordinal)
                || e.Clickable && (e.Class != "android.widget.Button" || !Steps.Any(s => s.Op == "tap" && s.Target == "label:" + e.Label))))
            throw new DeniedException("Unexpected test screen.");
        if (state + 1 < Steps.Count && Step.Find(tree, Steps[state + 1].Target!) is not { Class: "android.widget.Button", Clickable: true })
            throw new DeniedException("Missing or disabled test button.");
    }

    internal (string Before, string Name, string After) Transition(int used)
    {
        if ((uint)used >= Steps.Count || Steps[used].Op != "tap") throw new DeniedException("Expected a test action.");
        return (Steps[used - 1].Target![State.Length..], Steps[used].Target![Action.Length..], Steps[used + 1].Target![State.Length..]);
    }
}
