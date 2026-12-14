# Changelog

## Unreleased

- Prefer an unambiguous nested control when recording a tap; ask before using coordinates when controls overlap or share selectors. Reject obstructed selector centers during recording and replay. Recheck the UI before recording a reviewed coordinate and discard pending taps when the recording or session ends.

## 0.1.1 — 2026-12-14 · Test a form with Codex

- Add a time and action budget for one APK on one isolated device. Only the pinned offline demo permits autonomous input. Custom test apps support presence checks for approved markers.
- Support exact expected text on a selected element, MCP cancellation, a live activity view, automatic revocation and reconnection without restoring permissions.
- Review reports, export JSON and JUnit summaries and schedule a finite series of workflow replays.
- Bundle .NET 10.0.16 with the Windows MSI and ZIP, verify the Google Platform Tools ZIP on import and provide a smaller managed CLI package for .NET 10.
- Exercise the registration task with a real Codex model, including both error and success assertions. See [the agent guide](docs/agents.md).

- Require a clean Git checkout for release packaging and verify the revision embedded in all three managed assemblies. The 0.1.0 Windows binaries were built from the reviewed working tree before its final commit, so their informational version referenced the preceding commit.
- Normalize license and guide line endings in the distribution and order portable ZIP entries by ordinal path.
- Use a virtual path in embedded Source Link data and check portable debug metadata during packaging. The original Windows downloads were withdrawn because they included a local build path.
- The Android fixtures remain at Android version 0.1.0 and are byte-for-byte unchanged in the 0.1.1 bundle.

## 0.1.0 — 2026-12-14 · early access

- Windows desktop with English and German layouts, light and dark themes, ADB selection, live preview, click and drag, typed input and optional scrcpy.
- Local stdio MCP bridge, app grants, typed actions, emergency stop and activity metadata.
- Workflow v1 recorder, editor, delayed runs, local imports, community examples and JSON reports.
- APK installation, version fingerprints, scoped diagnostic capture, PNG comparison, CLI, .NET and JavaScript integrations.
- Offline Android registration fixture and optional Mobile approval app.
- Local testing and packaging scripts, Windows installer and static documentation.

Read [verification](docs/verification.md) for precise coverage and outstanding limitations.
