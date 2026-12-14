# CLI and SDK reference

The [portable CLI guide](cli.md) covers the separate .NET 10 ZIP and Ubuntu testing scope. Prefix commands with `dotnet ./droidlink.dll` in that archive.

Use the trusted absolute CLI path. The MSI default is `$env:LOCALAPPDATA\Programs\DROIDLINK\droidlink.exe`. Invoke it with PowerShell's call operator. Success writes one JSON document to stdout except for help and MCP. Progress and prompts use stderr. Exit codes: 0 success, 1 failed test, 2 invalid input or execution error, 130 interrupted outside a report. A cancelled run may return 1 with a stopped step.

| Arguments after droidlink | Scope |
| --- | --- |
| devices | Serial, state, model and transport for each ADB device. Keep local. |
| info SERIAL | Model, version, API, size, battery |
| apps SERIAL | Eligible installed third-party packages |
| version SERIAL PACKAGE | Version name, code, SHA-256 of installed base APK |
| pair IPv4:PORT | Six digits from stdin. Prefer desktop for masked entry. |
| connect IPv4:PORT | Private LAN debugging connection |
| install SERIAL APK SHA256 | Install or replace this exact local APK |
| validate FLOW | Parse, validate and normalize without device access |
| compare BASELINE.json CANDIDATE.json | [Offline comparison](cli.md#compare-two-runs-offline) of the same workflow. Exit 1 for a failing candidate or lost coverage. |
| compare-matrix LABEL BASELINE.json LABEL REPORT.json ... | [Offline fixture matrix](report-matrix.md) for 2–16 labelled runs. First pair sets the baseline. |
| run SERIAL FLOW OUTPUT | Show plan, prompt per step. Choose a fresh output directory. |
| run SERIAL FLOW OUTPUT --lab SHA256 | Explicit trust in a known offline demo build. Restricted subset only without prompting. |
| mcp | Current-user desktop bridge |
| mcp --lab emulator-PORT SHA256 | Isolated demo MCP session, 15 minutes |

The CLI is a local operator interface. It does not inherit desktop grants. Never give it wholesale to an untrusted agent. Review flows, packages and hashes before passing them. Use [MCP](agents.md) for untrusted requests.

## JavaScript

The [Node wrapper](../sdk/droidlink.mjs) uses execFile with an argument array. Import it in an ES module in the checkout:

```js
import { droidlink } from './sdk/droidlink.mjs';
const link = droidlink(process.env.DROIDLINK_CLI);
const plan = await link.validate('community/registration.json');
console.log(plan.name, plan.steps.length);
```

Use `await link.compare('before/report.json', 'after/report.json')` to read a [comparison](../schemas/comparison-v1.schema.json) without touching a device. Check `accepted`, not just `candidatePassed`: both exit 0 and exit 1 return results. Incompatible or invalid input rejects the promise.

Use [`link.compareMatrix(fixtures)`](report-matrix.md#sdks) for multiple reports. Assign each input a unique alias from `fixture-a` through `fixture-z`; the first is the baseline.

Pass an AbortSignal as the second factory argument to cancel. runLab returns the report even for an assertion failure. Check passed. The wrapper does not approve interactive actions.

## .NET

Reference src/Core/Core.csproj with .NET 10. The typed library is for trusted software. Choose a user-approved serial, not the first array item. A UI callback can authorize one action at a time. No callback means automated requests are denied unless the application explicitly trusts the Lab APK.

```csharp
using DroidLink;
var phone = await new Adb().Select(args[0]);
var flow = Flow.Load(args[1]);
using var session = new Session(phone, Phone.Demo, Step.Operations,
    TimeSpan.FromMinutes(10), trustedDemoSha256: args[2]);
var report = await session.Run(flow, args[3]);
return report.Passed ? 0 : 1;
```

For offline comparisons use `ReportComparison.Between(TestReport.Load(baselinePath), TestReport.Load(candidatePath))`. The output contains no identifiers, raw messages or artifact paths. The check compares a shared sequence of operations, not a workflow fingerprint.

Only pass a hash from a reviewed build of the included fixture. End a session with Stop or Dispose. For multi-device tests, create one session and report directory per explicitly selected serial. Use [the JUnit converter](../examples/junit.mjs) for local CI. See [workflow](../schemas/workflow-v1.schema.json) and [report](../schemas/report-v1.schema.json) contracts. A stdio client discovers MCP schemas through tools/list.
