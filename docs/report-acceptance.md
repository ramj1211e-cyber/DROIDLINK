# Offline registration: acceptance check

Use this check for [the registration workflow](../community/registration.json). It verifies the empty-form warning and successful registration are both still required, then checks the two runs step by step. Run from the checkout with Node 22+ and the [built CLI](build.md).

## No device required

```powershell
$cli = (Resolve-Path src/Cli/bin/Release/net10.0/droidlink.exe).Path
node scripts/report-acceptance.mjs $cli
```

This runs `validate` and `compare` with temporary **synthetic** reports. It checks eight passing steps with different timings and attempt counts, then simulates a failure at the first assertion. Expect one new failure and four steps not run. Reversing the comparison must show one recovery and four newly covered steps. No ADB, model, client account or saved report is required.

## Verify two independent runs

Use only a **disposable emulator without personal data**. Review the workflow and verify the demo APK against a trusted digest first. Install the same build for both runs; do not use a physical device. In PowerShell, with `$cli` from above:

```powershell
$serial = Read-Host 'Dedicated emulator serial'
if ($serial -cnotmatch '^emulator-[0-9]+$') { throw 'Expected a disposable emulator' }
$apk = (Resolve-Path artifacts/droidlink-demo.apk).Path
$pin = Read-Host 'Reviewed SHA-256 of this demo build'
if ($pin -ne (Get-FileHash $apk -Algorithm SHA256).Hash) { throw 'Unexpected APK' }
& $cli install $serial $apk $pin
if ($LASTEXITCODE) { throw 'Install failed' }

$dir = Join-Path artifacts/reports ([Guid]::NewGuid().ToString('N'))
foreach ($run in 'first','second') {
    & $cli run $serial community/registration.json "$dir/$run" --lab $pin
    if ($LASTEXITCODE) { throw "Registration failed: $run" }
}
node scripts/report-acceptance.mjs $cli --reports "$dir/first/report.json" "$dir/second/report.json"
if ($LASTEXITCODE) { throw 'Demo acceptance failed' }
```

The last command alone is offline and read-only. It requires different start times, all eight operations in order, no skips or artifacts, and the workflow's retry limits. It checks the comparison counters and each candidate-minus-baseline elapsed time, not a performance threshold. A generic `compare` pass alone cannot rule out **both** reports ending early or skipping the same assertion.

Reports do not include selectors, an APK digest, device identity or a workflow fingerprint. Different timestamps help catch accidental copies; they do not prove provenance. Keep the reviewed inputs and raw reports private. Never interpret a same-emulator rerun as evidence for another device.

## What was actually exercised

Windows CLI built from `8b9bd16`, tested with the 0.1.1 release demo on one fresh Android 11 (API 30, x86_64) emulator. The two CLI runs passed 8/8 each with no lost coverage. Client checks used separate temporary profiles, a pinned `mcp --lab` process and no model turns:

| Local client | Observed result |
| --- | --- |
| Codex CLI 0.163.0 | Via app-server, `devices` returned the demo and DROIDLINK denied a coordinate tap. All eight `act` steps passed; `inspect` confirmed `Registration passed`. |
| Claude Code 2.1.310 | `claude mcp list` showed the server connected. Connection only. |
| OpenCode 2.5.1 | `opencode mcp list` showed the server connected after startup. Connection only. |

For a repeat check, use a fresh, disposable client profile and the [client commands](agents.md) **without starting Desktop**, substituting the argument array `["mcp", "--lab", SERIAL, SHA256]` for `["mcp"]` only for this pinned demo. Run one client at a time. Never save a lab grant in your everyday profile. For OpenCode, keep the same isolated service running while checking: a first list may be empty, followed by `pending`. Only `connected` counts. Stop the test service and discard the temporary profile afterwards. See the [Codex app-server check](../scripts/codex-check.mjs) for the direct tool sequence.

These checks do **not** qualify an autonomous model, a desktop broker session, a physical phone, or Android tool calls from Claude Code or OpenCode.
