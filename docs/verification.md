# Verification record · 0.1.x

The initial 0.1.0 Windows bundle carried the previous Git revision in assembly metadata. Its public files matched the published hashes, but rebuilding from its final commit produced a different ZIP. Testing in two separate directories also revealed that the embedded Source Link map included a local build path. We withdrew both Windows downloads. The Android packages remain available. Release checks now inspect the embedded metadata and map source documents to a virtual path.

Tested on 14 December 2026. This is an early-access Windows build. The following is a record of actual work, not a compatibility guarantee.

| Environment | Evidence |
| --- | --- |
| Local .NET checks | 105 checks including invalid packages, ambiguous UI matches, password and foreign-node filtering, XML DTD rejection, budgets, marker redaction, invalid steps, duplicate properties, private-network address checks and workflow round trips. |
| Windows x64 | .NET 10 SDK 10.0.300. Built and started the WPF desktop. Captured the actual rendered layout in dark English and light German. Reviewed compact views and adjusted scrolling and background rendering. |
| Android 11 API 30 x86_64 emulator | Google emulator 37.3.10, WHPX, software graphics. Installed both APKs. Eight-step CLI registration passed. Tested the optional Mobile provider state off → approved → off. Recorded MKV with external scrcpy 5.1. |
| Desktop to emulator | The Debug verification path drove the manual action handler, saved seven recorded steps, loaded and replayed them, asserted the resulting registration and populated the selector list and screen. The screenshots here are from that run. |
| Emulator checks | 26 checks including APK identity and mismatch, permission denial, concurrent action limits, automatic revocation, expired grants, a scheduled series, cancellation, named-pipe transport, skip/retry/continue, memory capture, intentional demo crash with filtered exception log and foreground rejection. |
| Physical hardware | One authorized USB device reporting API 36. Installed and launched only the offline demo for the test. Verified its UI hierarchy, failed empty form validation and successful Nova42 registration in an eight-step CLI run. No physical-device crash test. No personal screenshots or serial numbers published. |
| Codex | In addition to app-server tests, a real signed-in Codex CLI 0.163.0 model used only the scoped MCP tools in a disposable emulator session. It read the grant and performed 11 actions including opening, inspecting, submitting the empty form, checking its exact validation text, entering Nova42 and verifying Registration passed. [Recorded excerpt at 8× speed](assets/codex-registration.gif). |
| Agent interaction | In a separate MCP exercise an agent read the emulator UI, entered Qi, observed the length error, appended 7 and verified success. No consumer account or cloud music service was used. |
| Distribution | Built twice from clean GitHub clones of b056f11. Both Windows ZIPs matched byte for byte, as did both managed CLI ZIPs. Compared all 277 files between MSI extraction and Windows ZIP, upgraded 0.1.0 to 0.1.1, checked a fresh per-user installation, shortcut, desktop launch and uninstall. Verified the Google Windows ZIP import and rejection of an unknown file. |
| Web | Opened local static site in Chromium at 1280 and 375 px. Checked width at 320 px. Tested gallery switching and FAQ expansion. |

Additional checks included an actual per-user MSI installation, Start menu shortcut, desktop launch and clean uninstall. A second Android build with the same local test key produced identical SHA-256 values for both APKs. The Windows debug harness exercised the actual Stop button during a wait and denied a captured screenshot at the second prompt, verifying that no pixels were returned. A separate stdio process test covered malformed input, initialization order, command rejection and recovery.

## Limitations

- No verified wireless pairing on a physical LAN, manufacturer-wide compatibility, fresh Windows VM, macOS or native Linux USB. The managed CLI ran under Ubuntu on WSL with the Windows ADB client and emulator. Normal user workflows remain attended, including a scheduled series with the app open.
- Claude Code 2.1.310 and OpenCode 2.5.1 connected to the stdio server in isolated profiles. No model turn for either client. No end-to-end account actions in Spotify or Firefox or guarantee of accessible controls in games.
- The Windows executable and MSI lack Authenticode signing. The Android apps are for testing, signed with a local test key. The Windows packages include .NET 10.0.16. Download ADB and optional scrcpy separately.
- Simple ASCII input only. Android, logcat and the command-line tools can emit English messages in German mode. UI Automator can take seconds per step or fail on animated screens. Timing, focus, overlays and orientation changes can affect selection. No claim of atomic screen isolation.
- Mobile is a secondary veto over ADB. It cannot authorize Android debugging, retract actions or guarantee an instantaneous stop. Main-window Esc requires focus. Separate CLI processes require separate cancellation.
- Hosted Actions could not start on the maintainer account. An [isolated Linux check](../ops/linux-ci) tests public main on a separate server. There is no independent security audit. These checks do not cover every desktop interaction or certify unattended use on private phones.

[Reproduce checks](build.md) · [Threat model](../SECURITY.md) · [Roadmap](../ROADMAP.md)
