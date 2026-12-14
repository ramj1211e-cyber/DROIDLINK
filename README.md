<p align="center"><img src="docs/assets/mark.png" width="82" alt="DROIDLINK"></p>

# DROIDLINK

**Give your AI a smartphone.**

Connect an Android device to a Windows desktop, inspect a screen, record a repeatable test and let a local MCP client request individual actions. The desktop, CLI and automation engine share the same Android operations. No DROIDLINK account, backend, subscription, analytics or model key.

**0.1.1 · early access** · [Website](https://ramj1211e-cyber.github.io/DROIDLINK/) · [Download](https://github.com/ramj1211e-cyber/DROIDLINK/releases) · [Deutsch](docs/de.md) · [Evidence and limitations](docs/verification.md) · [Security](SECURITY.md)

![DROIDLINK showing the offline registration app on an Android emulator](docs/assets/control.png)

## First test in five steps

1. On Windows x64, install the **[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)** and extract Google's [SDK Platform Tools](https://developer.android.com/tools/releases/platform-tools). Keep the entire platform-tools folder together.
2. Verify the [release](https://github.com/ramj1211e-cyber/DROIDLINK/releases) checksums, then install the MSI or unzip the portable build. Both are unsigned. Start **DROIDLINK**. Under **Settings**, select the extracted `adb.exe` if needed.
3. On a spare Android device, enable developer options and USB debugging. Connect a data cable, verify the host and authorize it. Select the device. For Android 11+ wireless pairing, see [Setup](docs/install.md).
4. In **Developer**, choose the release demo APK and confirm installation. In **Devices**, select the device again, select **org.droidlink.demo** and start a local session. Choose **Open app**, then **Start preview**.
5. Under **Community**, review **Offline registration**, then **Review & run**. Inspect and approve each request. The test checks a rejected empty alias, types Nova42 and verifies **Registration passed**. Open **Reports** for JSON. Stop with **Esc** in the desktop window.

## Choose a workflow

| Goal | Start here |
| --- | --- |
| Connect multiple devices, click, swipe, type or record | [Control and developer guide](docs/manual.md) |
| Use Codex, Claude Code, OpenCode or a local client | [MCP guide](docs/agents.md) |
| Record a test, change selectors, delay a run | [Workflow v1](docs/workflows.md) · [Library](community) |
| Build, install, test and export JUnit | [SDK and CLI](docs/sdk.md) · [Build guide](docs/build.md) |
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
