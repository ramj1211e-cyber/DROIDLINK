# Desktop handbook

## Select and control

Devices refreshes periodically. New transports appear automatically. Select one to read metadata and list eligible installed user packages. Filter by package name, choose one and start a 15-minute local session. Device changes, loss of a transport or expiry revoke access. ADB can rediscover devices automatically. Select again after a reconnect. Agent grants never follow a reconnect.

Live control → Open app resolves the package launcher. Start preview polls the screen. Click or drag inside the live image. Use Inspect UI to see unique tappable selectors and choose Tap element. Focus an Android text field and use Send text or Enter. Only simple ASCII test strings are accepted. Password fields and unavailable accessibility nodes cannot be targeted by text input. Back may leave the app, in which case further screen access stops. Save PNG with Screenshot.

For high-rate manual control install a trusted [scrcpy](https://github.com/Genymobile/scrcpy) distribution separately, keep its companion files together and locate scrcpy.exe in Settings. Mirror opens its own window with native mouse and keyboard handling. Record video writes MKV without audio. Close the window normally to finalize. This manual window can show the **entire device**. No agent can start it. scrcpy actions do not enter the workflow recorder. Use the built-in preview to record steps.

## Automations

Start with New in Automations. Open Live control, start preview and press Record steps. Use the integrated controls. Successful actions append to the current plan. Inspect and tap by selector when available. The recorder checks both where you clicked and the center that a selector would tap. If a fixed coordinate is offered instead, deny it unless the point is safe on the current screen. Prefer stable IDs when testing in several languages. Never type secrets. Finish recording to edit steps, add assertions and save. Local copies appear under Community. Import never starts execution. See [workflow semantics](workflows.md).

## Developer

Selecting an APK computes SHA-256. Installation requires a separate confirmation and Android signing checks. A local history records time, device model and hash. Installed version shows the current package version and hash. Keep your own signed APKs for switching builds. Android may reject downgrades and signature changes. There is no automatic uninstall, data wipe or signing bypass.

Collect reads CPU and memory when available, recent exits on supported releases and a bounded subset of logcat filtered by process and UID. Export writes the contents of the displayed report as a ZIP. Logs can contain personal data. Review locally. Test runs opens the workflow report directory. Compare two images expects equal PNG dimensions. Pink pixels changed, dark pixels matched. Status bar times, animations and anti-aliasing can cause differences.

## Compare saved runs

Open **Reports** after at least two local runs. Select the reference run, click **Use as baseline**, then select another run of the same reviewed workflow. The comparison lists status changes from the baseline to the selected run. A newly skipped or unreached check needs review even when the selected run says **Passed**. The baseline stays selected while you check other entries; **Clear baseline**, refreshing or leaving Reports clears it. Comparing does not start a run, access devices, open attachments or change the ZIP export.

Use the [offline CLI](cli.md#compare-two-runs-offline) for files outside the recent list or to get per-step time differences. Verify workflow versions yourself: the reports record the app, workflow name and operations, not the exact selectors, expectations or device identity.

## Mobile

The optional Android companion adds a second interlock on an **already authorized** ADB connection. It cannot grant Android debugging. Install the Mobile APK manually. In Agents select Require Mobile approval. Confirm that the target and six displayed characters match on both devices. Allow first in Mobile, then on Windows. The ten-minute grant lives in Android process memory. Return to the target app before observing it. Reopen Mobile from Recents and tap Stop session to revoke. Desktop checks the challenge periodically and around operations. Process death or disconnect can end the session. Do not rely on instant delivery when the device is busy. The companion shows its own approval period, not proof the PC is connected. Stop it explicitly when done.

## Safety and storage

Esc while DROIDLINK has focus, or the red Stop button, cancels the desktop session, queued replay, approval prompts and preview. Ctrl+C cancels separate console runs. These are separate processes. Stop cannot undo completed actions or always retract an Android command already dispatched. Activity stores up to 300 recent events in memory. The local JSONL file rotates around 1 MB with one backup. It contains operation, outcome, timestamp and source. No screenshots or typed values are included. Workflows can store text. Review reports and remove sensitive exports yourself.
