# Portable DROIDLINK CLI · .NET 10

This ZIP contains a framework-dependent console application, the JavaScript wrapper, a JUnit converter, schemas, notices and reviewable examples. No installer or admin rights are required. The graphical desktop is a separate Windows download.

## Quick check on Linux x64

Install the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) and extract the [Android Platform Tools](https://developer.android.com/tools/releases/platform-tools). Keep the tools together. Put their directory on PATH in this shell or set ANDROID_HOME to the SDK root. Compare the ZIP with SHA256SUMS.txt before extracting it. Open a shell in the extracted directory.

```sh
dotnet --list-runtimes
dotnet ./droidlink.dll --help
dotnet ./droidlink.dll validate community/registration.json
dotnet ./droidlink.dll devices
```

Device identifiers are private. Choose only a dedicated emulator you control. Download the matching demo APK separately, verify its hash against the release manifest and set the variables for your own AVD and download.

```sh
serial=emulator-5554
apk=../DROIDLINK-0.1.1-demo.apk
sha256sum "$apk"
# After verifying the file, use its hash to pin the installation and the test.
digest=$(sha256sum "$apk" | cut -d' ' -f1)
dotnet ./droidlink.dll install "$serial" "$apk" "$digest"
dotnet ./droidlink.dll run "$serial" community/registration.json "./run-$(date +%s)" --lab "$digest"
```

The example checks an empty submission, enters a synthetic alias and asserts success. Normal runs prompt for each step. The Lab switch restricts unattended steps to a reviewed, hash-pinned DROIDLINK demo. Never trust a hash provided by an external workflow. Use Ctrl+C to cancel. Review reports before sharing them.

## Scope

- The CLI was exercised under Ubuntu x64 on WSL with the Windows ADB executable exposed through a local wrapper and an Android emulator. Native Linux USB, macOS and Linux graphical control have no test evidence in this release.
- The ordinary MCP desktop bridge needs the Windows desktop and the Windows CLI together. On other platforms, only the separate emulator Lab mode can serve MCP without a desktop. Launch `dotnet` with the absolute DLL path followed by `mcp --lab emulator-5554 SHA256` on your own test emulator.
- Node examples in the SDK expect an executable. Use the Windows executable, a native CLI build or a small local wrapper that forwards arguments to `dotnet /absolute/path/droidlink.dll "$@"`. Never forward arguments through eval.

[CLI and SDK](https://github.com/ramj1211e-cyber/DROIDLINK/blob/main/docs/sdk.md) · [Security](https://github.com/ramj1211e-cyber/DROIDLINK/blob/main/SECURITY.md) · [Workflow format](https://github.com/ramj1211e-cyber/DROIDLINK/blob/main/docs/workflows.md)
