# Autonomy for a developer test build

**Source preview, not part of the 0.1.1 downloads.** This is an opt-in alternative to read-only marker checks. Run a small, pre-reviewed test of **your own offline Android build** on a disposable emulator. This is not a general phone controller. It does not enable unattended input on phones, production apps or arbitrary APKs.

## Try the Counter sample

Start with the [local toolchain](build.md), a newly created, empty Android SDK AVD and a trusted desktop. Do not sign into the AVD or load any personal data. Use an isolated environment; the opt-in property below identifies an intended test emulator but is not a proof of isolation. Do not reuse a personal AVD. The test build itself requests no permissions.

1. From the repository root, build the sample only: `pwsh ./scripts/android.ps1 -App qa`. It is not included in the default Android build or public release bundle. Review the [app](../android/qa/Counter.java), [test helper](../android/qa/TestActions.java) and [plan](../android/qa/assets/droidlink-test-v1.json) before installing.
2. Start the dedicated AVD from the SDK emulator directory, replacing `DroidLinkQA` with its name. Use an unused port. Do **not** substitute a physical device.
   ```powershell
   emulator -avd DroidLinkQA -port 5580 -no-snapshot -read-only -prop qemu.droidlink.qa=1
   ```
3. After boot, verify the emulator with `adb -s emulator-5580 emu avd name`. Install your local test-only package and open it:
   ```powershell
   adb -s emulator-5580 install -t artifacts/droidlink-qa.apk
   adb -s emulator-5580 shell am start -W -n org.example.counter.droidlinktest/.Counter
   ```
   The initial state is **Items: 0**. Keep the Activity in the foreground. The counter uses only in-memory test values. The package is intentionally test-only, so installation requires the SDK's `-t` switch. A regular install request from an agent cannot install it.
4. Build both components (`pwsh ./scripts/check.ps1`) and start Desktop (`dotnet run -c Release --project src/Desktop`). Use the [local MCP bridge](agents.md) from this build (`src/Cli/bin/Release/net10.0/droidlink.exe mcp`), not an installed 0.1.1 bridge. Start a local session for the emulator and Counter under **Devices**. Do not grant general agent access.
5. In your trusted MCP client, call `devices` once. The no-grant response is expected. Copy the **MCP connection** label (three groups of four characters) from the tool result. Leave this client open. In **Autonomy**, tick the developer test plan and isolation confirmations and enter that label. A label only helps you select the live connection locally. It is not a token and is never an MCP argument.
6. Keep a five-minute limit and an action budget of at least five. Choose **Review limits**, select the same local APK and verify the connection, device, package, SHA-256 and **all** listed steps. The budget is reduced to the exact plan length. Decline if anything is unfamiliar.
7. Only the chosen connection can now read `devices` and use `act` with the exact `grant.steps` in order. Example instruction:

   > Use only DROIDLINK. Read the granted developer test plan. Verify that it contains only the approved sequence: assert empty, increment, assert added, reset, assert cleared. Call act once per listed step in order. Never send text, coordinates, inspect, screenshots or retries. Stop if anything differs.

The label on the two buttons is stable, independent of the visible text. The final state is deliberately **cleared**, not **empty**, even though both display zero. The last assertion revokes access. Press **Esc** in the focused desktop window to stop earlier. To repeat, first close and reopen the sample in a new local session and explicitly grant another run.

## Add a test flavor to your own app

- The application ID must end in `.droidlinktest`. Use a separate, debuggable, `android:testOnly="true"` build with no requested permissions, no shared user and no production services, credentials or side effects. Keep this helper out of shipping builds. Only a **single APK up to 64 MiB** is supported. The emulator must use Android user 0 and have no other user-installed applications except optional DROIDLINK Mobile.
- Embed exactly one UTF-8 `assets/droidlink-test-v1.json` (maximum 4096 bytes) in the APK. The application ID in the plan must match the installed package. The build file's digest is checked against the installed package. The plan is never accepted from an MCP call or fetched from the app's UI.
- Declare 1–6 actions and one more state than actions. States are distinct. Names are 1–24 lowercase ASCII characters, starting with a letter, followed by letters, digits or underscores. Do not encode private data in names: the agent sees the **approved names and order**. No branches, loops, scripts, retries or parameters are allowed.
- Use one visible non-clickable `android.widget.TextView` with the content description `droidlink.test.state.NAME`. Each approved action must be a named `android.widget.Button` with description `droidlink.test.action.NAME`. No other clickable control, password, WebView or editable field belongs in this test surface. The action must synchronously advance the state on the UI thread.
- Copy the [test-only helper](../android/qa/TestActions.java) into this test flavor, adapt the Java package and hardcode the allowed transitions as shown in [Counter.java](../android/qa/Counter.java). Register on resume and unregister on pause. The foreground helper accepts a package-scoped, registered-only broadcast from a sender with Android's DUMP permission. It checks the current state, the named button, the expected next state and window focus. A planned `tap` calls that button's `performClick()` **inside the test app**, not a device-wide touch. This tests the handler and state change, not physical touch geometry.
- Review your handler code separately. The plan and emulator checks cannot prove a handler is harmless, that an emulator is disposable or that a user with separate shell privileges follows the plan. Use a trusted machine, an offline test build and one sandboxed client. Do not use this with purchases, messages, credentials, deletion, protected data or other consequential operations.

## Failure behavior and verification

The grant is single-use, tied to one live MCP connection, the selected emulator, Android boot, app and APK digest. Closing the bridge, revoking the session or reaching the time limit ends access. Another connection cannot read the plan, spend its budget or take it over. Restarting the bridge requires a fresh review. This identifies a connection, not a model or the person using it: do not share one stdio process between agents. Each step is checked against the immutable plan. Unexpected input, API changes that prevent verification, a stale state, a mobile veto, disconnection or expiry stop the run. The app must already be in the foreground. The agent gets a success/failure status, not screenshots, logs or raw UI data. A cancellation cannot undo an action already delivered.

The default checks run two synthetic MCP clients through the CLI stdio handler, an isolated named pipe and offline Counter fixtures, with no Android SDK or phone required. For the supplied Counter only, a developer can additionally run the broker checks on a fresh instance at its initial state, without a desktop client or model. That check uses its own private test pipe, not the live Desktop endpoint.

```powershell
pwsh ./scripts/check.ps1
dotnet run -c Release --project src/Tests -- --test-plan emulator-5580 artifacts/droidlink-qa.apk
```

The optional integration check covers ordered actions, out-of-order rejection, one-use/session binding, local expiry, mobile veto, installation denial, redacted results and revocation. Exit the disposable emulator when finished. Do not publish local APKs, keys or reports.
