# Compare several fixtures offline

Use `compare-matrix` on **finished reports from the same reviewed workflow**. The first pair is the baseline. Each further pair compares a separate run against it. Reports can come from different test devices, builds or runs. This command does not connect to Android or infer which device produced a file.

```sh
droidlink compare-matrix fixture-a ./reference/report.json fixture-c ./third/report.json fixture-b ./second/report.json
```

On Windows use `droidlink.exe`. For a managed build, use `dotnet ./droidlink.dll` instead of `droidlink`. Use a build whose `--help` lists `compare-matrix`. For two unlabelled files, see the [two-run comparison](cli.md#compare-two-runs-offline).

- Supply **2–16** label/file pairs, up to 512 KiB per report. Assign a unique alias from `fixture-a` through `fixture-z` to each. No free-text names, serials, addresses or model strings.
- The [matrix JSON](../schemas/report-matrix-v1.schema.json) contains `baseline` and an array of `candidates`, sorted by alias regardless of input order. Each has a `fixture` and a [pair comparison](../schemas/comparison-v1.schema.json). Keep both schemas together for local validation.
- **Exit 0:** `accepted` is true; every candidate passed without losing baseline coverage. **Exit 1:** at least one candidate failed, stopped or lost coverage. Both exits return the full matrix. `rejected` counts candidates, not steps. **Exit 2:** invalid or ambiguous inputs; no partial JSON.
- If one candidate now skips a previously attempted check, its `candidatePassed` can still be true. Use `comparison.accepted` for that fixture and `accepted` at the top level for the whole group. Timing changes alone do not reject a run.

## Avoid misleading results

The package, workflow name and ordered operations must agree. Shorter reports must end with a failure or stop. If the baseline failed early, longer candidates must also agree with each other beyond that point.

Two inputs with the same start instant, operations, statuses, attempt counts and timings are indistinguishable. Copying a file, changing its time zone or redacting details does not create another run. Use separate runs. Different results with the same timestamp are allowed.

A label is not evidence of device identity. Reports do not include a workflow fingerprint, so the command cannot verify identical selectors, app builds, expectations or hardware. Check those independently. For a strict eight-step demo check, use [registration acceptance](report-acceptance.md).

The command only reads the specified reports. It does not open their artifacts, contact ADB, scan report directories or save label mappings. Raw paths, report names, packages, timestamps and free-text details are omitted. Use local files and neutral paths: shell history may retain arguments, and operations and timings can still reveal behavior.

## SDKs

```js
import { droidlink } from './sdk/droidlink.mjs';
const link = droidlink(process.env.DROIDLINK_CLI); // absolute native executable path
const matrix = await link.compareMatrix([
  { fixture: 'fixture-a', path: './reference/report.json' },
  { fixture: 'fixture-c', path: './third/report.json' },
  { fixture: 'fixture-b', path: './second/report.json' }
]);
for (const { fixture, comparison } of matrix.candidates) {
  console.log(fixture, comparison.accepted, comparison.lostCoverage);
}
if (!matrix.accepted) process.exitCode = 1;
```

The promise resolves for exit 0 or 1. Invalid inputs reject it. Cancellation preserves `AbortError` without carrying the subprocess command line.

```csharp
using DroidLink;
var matrix = ReportMatrix.Compare(
    ("fixture-a", TestReport.Load("./reference/report.json")),
    ("fixture-b", TestReport.Load("./second/report.json")),
    ("fixture-c", TestReport.Load("./third/report.json")));
Console.WriteLine(Wire.Encode(matrix));
return matrix.Accepted ? 0 : 1;
```

## Reproduce without a device

Run [the checks](build.md), then `node scripts/report-matrix-check.mjs src/Cli/bin/Release/net10.0/droidlink.exe` on Windows with Node 22+. Use the corresponding native executable on other systems. The script generates temporary **synthetic** fixtures, including an early failure, divergent candidates, duplicate runs, skipped coverage and the 16-report limit. This tests the CLI and SDK, not a hardware fleet.
