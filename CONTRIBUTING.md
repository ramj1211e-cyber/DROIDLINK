# Contributing to DROIDLINK

Start with [the local build](docs/build.md). Pick a small, testable improvement. Discuss new permissions or breaking format changes in an issue before implementation.

1. Fork, create a focused branch and retain the license and notices.
2. Keep the .NET core portable. Use typed Android operations and a cancellation token. No shell escape hatch. Treat device content and contributions as untrusted.
3. Add positive and denial tests. Run scripts/check.ps1. For Android changes use a dedicated test emulator and distinguish that evidence from physical device checks.
4. Update English and German UI copy, docs and relevant schemas. Inspect screenshots at normal and small sizes.
5. Submit a pull request describing behavior, risk and evidence. Do not commit local credentials, APKs, personal data or raw device logs. No hosted Actions run is required.

[Workflow proposals](community/README.md) are welcome. All contributions are under Apache-2.0. Only submit material you have the right to license. For vulnerabilities follow [SECURITY.md](SECURITY.md).
