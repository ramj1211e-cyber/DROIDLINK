# Windows installer compatibility and signing

DROIDLINK still builds with WiX 3.14.1. The checks here evaluate the **output**, independently of the packaging tool that produced it. They do not download another toolchain, install a certificate, sign files or grant trust. A passing check is not a migration or a signed release.

## Check a release locally

Use PowerShell 7.2+ on Windows and a trusted build from the matching source version. Run from the repository root.

```powershell
./scripts/verify-release.ps1 -Release ./artifacts/release -CheckInstaller
```

This runs the existing release checks, including administrative MSI extraction, byte comparison against the ZIP, and execution of the packaged CLI. **Do not run it on an untrusted installer.** A checksum bundled with an installer is not independent proof of its publisher.

The additional check opens the installer database read-only. It checks the current x64 per-user layout and embedded cabinet, version and upgrade family, same-version upgrade and downgrade rules, Start menu target, feature membership, stable component identities, registry key paths, and file inventory. It reports Authenticode status for the MSI, Desktop and CLI launchers. `Report only` accepts unsigned builds and does **not** certify their signatures.

To inspect just one candidate without running its code, point the standalone check at the MSI and the matching unpacked application folder (the folder containing `DroidLink.Desktop.exe`). Use a trusted folder supplied by the build. Relative paths here are examples, not implicit defaults.

```powershell
$msi = './artifacts/release/DROIDLINK-0.1.1-win-x64.msi'
$app = './artifacts/candidate/app'
./scripts/test-windows-package.ps1 -Msi $msi -Payload $app
./scripts/check-windows-package.ps1 -Msi $msi -Payload $app
```

The standalone check compares MSI file paths and sizes, not cabinet bytes. The second command exercises failure cases by changing only in-memory table data and simulated signature objects. It never writes to the original MSI. Neither is a substitute for the complete release check.

## Require a signed candidate

After the publisher has selected and independently verified a public code-signing certificate, pin the SHA-256 digest of its DER certificate (64 hexadecimal digits, **not** a private key, the MSI checksum, or the usual SHA-1 thumbprint). Supply it explicitly, for example:

```powershell
./scripts/verify-release.ps1 -RequireSignerSha256 $env:DROIDLINK_SIGNER_CERT_SHA256
```

A missing or malformed explicit pin fails. A valid pin enables the contract check and requires Windows to report a valid, embedded Authenticode signature with a timestamp certificate and the same pinned signer on all three files. A catalog signature alone does not satisfy this policy. The MSI is checked before administrative extraction; both extracted launchers are checked before the CLI is run. Windows may consult its configured trust and revocation services. The policy does not verify each runtime DLL, the managed CLI ZIP, the Android test certificates or independent timestamp/revocation policy. Use the same parameter with `test-windows-package.ps1` to check a candidate without administrative extraction.

The 0.1.1 Windows artifacts are unsigned, so the strict check should reject them. If signing is adopted later, sign the launchers before assembling the MSI and portable ZIP, then sign the final MSI, regenerate checksums and verify the final downloads. Record the signer rollover separately; never put credentials or private keys in the repository.

## Before replacing the legacy builder

1. Review the [upstream WiX support window and maintenance terms](https://docs.firegiant.com/wix/) or the chosen alternative. Select a maintained version, record its provenance and pin its dependencies before evaluation.
2. Build the baseline and candidate from the same revision and payload. Compare the candidate with the contract above; review any intentional changes rather than disabling a failed check.
3. On a disposable Windows VM, exercise fresh per-user install, launch, repair, upgrade from the previous release, downgrade rejection and uninstall. Verify shortcuts, application data and rollback. This script checks selected database rows, not Windows Installer behavior on a target machine.
4. Only switch the default after the checks and review pass. Do not copy local logs or signing material into releases.

References: [Windows Installer database access](https://learn.microsoft.com/en-us/windows/win32/msi/installer-opendatabase), [upgrade rules](https://learn.microsoft.com/en-us/windows/win32/msi/upgrade-table), [Authenticode verification](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.security/get-authenticodesignature).
