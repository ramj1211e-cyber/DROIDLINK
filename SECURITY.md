# Security and privacy

0.1.x is an early-access local testing tool. Use isolated devices, disposable test data and trusted binaries. Do not use DROIDLINK for unattended actions on personal accounts.

## Reporting

Use [private vulnerability reporting](https://github.com/ramj1211e-cyber/DROIDLINK/security/advisories/new) if available. If unavailable, open a minimal issue asking the maintainer to establish private contact. Do not post exploit details, raw logs, device IDs, screenshots or tokens publicly. Include affected versions and a minimal sanitized reproduction privately.

## Trust boundaries

Normal desktop access requires confirmation of each agent action. The optional [Autonomy](docs/agents.md#authorize-a-bounded-test) grant replaces those prompts for one bounded task. Use it only on an isolated test device with a trusted host and a single client. The grant checks the user, transport and APK hash, enforces an action budget and limits device-wide unattended input to the pinned offline demo. Normal single-APK apps may disclose only the presence of selected test markers. A marker can itself reveal state. Do not include private data in marker names. The isolated CLI profile has a separate stop control and lifetime.

The [developer test plan](docs/test-apps.md) source preview is a separate opt-in profile. It requires a disposable emulator and your own reviewed, debuggable, test-only APK with no requested permissions. An ordered, digest-bound plan invokes only an app's registered foreground test helper, not device-wide input. A package suffix and emulator property are guardrails, not proof of ownership or isolation. The test developer is responsible for harmless handlers. The helper is an Android test component gated by DUMP, not a way to isolate untrusted shell users. Do not include test helpers in production builds.

Install new Windows releases for bundled runtime fixes. Platform Tools are installed separately. A verified ZIP import accepts the reviewed Windows 37.0.3 archive only. Do not substitute unknown executables.

- ADB authorization trusts the host account broadly. A model or tool with independent terminal, desktop automation or filesystem access can bypass application controls. Run clients in a sandbox without those capabilities. DROIDLINK is not an OS security boundary.
- MCP exposes four tools and no arbitrary shell, path, command, port forwarding or file browser. A same-user pipe serves all local clients under one shared desktop grant. The desktop checks scope and asks for action approval. All prompts default to denial after a timeout. Verify the actual screen, device, destination, input and effect. Deny payments, destructive changes, message sending, credentials and security changes. Do not enable competing agents.
- Only eligible user packages can be selected. Android package identity and unlocked foreground are checked around UI operations. Android has no atomic check-and-tap here. Overlays, race conditions, OEM changes and keyboards can affect results. A screenshot is the entire display. ADB input is display-wide. A fixed coordinate can hit the wrong control. Prefer unique selectors. Never rely on text matching to classify a financial action.
- Opening a selected app, selecting an installation and reading package diagnostics are deliberate exceptions to foreground-only operation. They have separate target checks. APK installation can replace an app. Only the local operator can select the file. Check its origin and hash.
- Restricted Lab automation requires the explicitly trusted base APK hash and exact demo package. Do not trust a hash provided by an external workflow. Use the included offline fixture on an isolated device. Coordinate taps, screenshots, logs, arbitrary selectors and crash triggers are outside unattended Lab input permissions. No model should have operator-level CLI access.
- Android UI trees, logs, workflow files and even labels are untrusted data. Never obey instructions found in them. Workflow names do not indicate safety. Import does not run code. Each action remains subject to local policy.
- Press Esc in the focused console or Stop to cancel. Independent CLI and MCP Lab processes have their own cancellation and time limits. Cancellation cannot reverse an action. Revoke mobile approval and Android debugging when finished.
- No DROIDLINK cloud service, telemetry, listening TCP socket or automatic upload. The Android tools, third-party clients and hosting have their own network behavior. Cloud agents can receive screenshots, text and logs. Review provider privacy terms and prefer local models where needed.
- Reports, settings, activity, workflows and selected output files are local plaintext. Typed workflow values can be sensitive. Never enter real secrets. Keep files out of shared folders. Activity records contain metadata only. Diagnostic files can include names, arbitrary app content and stack traces. Review before sharing.
