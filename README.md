<p align="center"><img src="docs/assets/mark.png" width="82" alt="DROIDLINK"></p>

# DROIDLINK

**Test an Android app with Codex or record the steps yourself.**

Does your form reject an empty name? Does a valid one still work after an update? DROIDLINK connects a real Android device or emulator to your Windows desktop. Inspect controls, save a test, replay it after each build and share a small report with the team. No DROIDLINK account, subscription or telemetry.

**0.1.2** · [Website](https://ramj1211e-cyber.github.io/DROIDLINK/) · **[Download for Windows x64](https://github.com/ramj1211e-cyber/DROIDLINK/releases/latest)** · [Deutsch](docs/de.md) · [Evidence and limitations](docs/verification.md) · [Security](SECURITY.md)

![DROIDLINK showing the offline registration app on an Android emulator](docs/assets/control.png)

## First test in five steps

1. Download the Windows x64 MSI or portable ZIP and the demo APK. Verify the [release](https://github.com/ramj1211e-cyber/DROIDLINK/releases) checksums. Install the MSI or extract the whole ZIP. Both Windows builds include .NET 10 and are unsigned.
2. Start **DROIDLINK**. If ADB is missing, use **Devices → Get Platform Tools** to download Google's [SDK Platform Tools](https://developer.android.com/tools/releases/platform-tools). Select the official Windows ZIP in the app, or locate your trusted `adb.exe`.
3. On a spare Android device, enable developer options and USB debugging. Connect a data cable, verify the host and authorize it. Select the device. For Android 11+ wireless pairing, see [Setup](docs/install.md).
4. In **Developer**, choose the release demo APK and confirm installation. In **Devices**, select the device again, select **org.droidlink.demo** and start a local session. Choose **Open app**, then **Start preview**.
5. Under **Community**, review **Offline registration**, then **Review & run**. Inspect and approve each request. The test checks a rejected empty alias, types Nova42 and verifies **Registration passed**. Open **Reports** for JSON. Stop with **Esc** in the desktop window.

## Try it with Codex

Open **Agents**, copy the Codex command into PowerShell in a trusted project and restart your client. On an isolated emulator with the release demo, choose **Autonomy**, review the limits and approve the offline registration test. Use one trusted local client at a time. Try this task.

> Use only DROIDLINK. Read the device grant. Open the demo, inspect it and test the empty registration form. Verify the error. Tap the alias field, enter one approved test name and submit. Assert the exact status and tell me what changed.

In the recorded test, Codex verified **Use 3 to 24 letters or digits**, entered **Nova42** and verified **Registration passed**. The demo creates no account. On your own apps use individually approved actions or pre-approved marker checks. Version 0.1.2 also offers an experimental [fixed developer test plan](https://github.com/ramj1211e-cyber/DROIDLINK/blob/main/docs/test-apps.md) for your own test-only build on a disposable emulator. Update Desktop and CLI together. [Connect and set limits](docs/agents.md).

<details>
<summary>Watch the real Codex test on Android 11 (12 seconds, 8× speed)</summary>

<img src="docs/assets/codex-registration.gif" alt="The empty form displays an error. Codex enters Nova42 and the demo shows Registration passed." width="324">

</details>

## Choose a workflow

| Goal | Start here |
| --- | --- |
| Connect multiple devices, click, swipe, type or record | [Control and developer guide](docs/manual.md) |
| Use Codex, Claude Code, OpenCode or a local client | [MCP guide](docs/agents.md) |
| Record a test, change selectors, delay a run | [Workflow v1](docs/workflows.md) · [Library](community) |
| Build, install, test and export JUnit | [SDK and CLI](docs/sdk.md) · [Build guide](docs/build.md) |
| Run the managed CLI on Ubuntu or Windows | [Portable .NET 10 CLI](docs/cli.md) |
| Require a second approval on Android | [Mobile](docs/manual.md#mobile) |
| Understand boundaries, failures and limitations | [Architecture](docs/architecture.md) · [FAQ and troubleshooting](docs/help.md) |

## Run from source

Use PowerShell 7.2+, Git and the .NET 10 SDK. Open a terminal in your own checkout.

```powershell
git clone https://github.com/ramj1211e-cyber/DROIDLINK.git
cd DROIDLINK
./scripts/check.ps1
dotnet run --project src/Desktop
```

With JDK 17 and Android SDK 36 configured, `./scripts/android.ps1` builds both Android packages. The [build guide](docs/build.md) covers verification, packaging and local automation without GitHub Actions.

## The trust boundary

Use a test device. ADB authorizes the computer broadly. DROIDLINK restricts requests through its own tools. A client with separate shell or file permissions can bypass that boundary. Keep clients sandboxed. Sessions are bound to one transport and one approved package. Agent access starts off. Normal agent and replay steps ask for local confirmation. A tightly limited CLI Lab mode accepts a trusted demo APK hash for unattended testing.

Android screens can show notifications, overlays and private data. Cloud agents may transmit anything you approve to their providers. Never enter real secrets. The optional scrcpy window is manual and device-wide. Android protections remain in force. See [SECURITY.md](SECURITY.md).

## Project

[Roadmap](ROADMAP.md) · [Development gates](PLAN.md) · [Contributing](CONTRIBUTING.md) · [Code of conduct](CODE_OF_CONDUCT.md) · [Changelog](CHANGELOG.md)

Apache-2.0. See [LICENSE](LICENSE), [NOTICE](NOTICE) and [third-party information](THIRD_PARTY.md).
