# Community library

Browse and review the JSON files here. Download a raw file and use **Automations → Import**. Imports only populate the editor. Save local copies under Community or export to a file you control.

| Workflow | Scope |
| --- | --- |
| registration | Offline positive and negative registration, tested on the Lab APK |
| negative | Empty form regression |
| capture | Capture an approved app baseline, includes the visible display |
| health | App-scoped diagnostics. Review before sharing. |
| playlist | Conditional Play control in Spotify. Requires the right screen and English label. |
| daily | Firefox bookmark navigation on matching English versions |

The two third-party examples are unverified recipes. A missing condition skips the corresponding step. Edit selectors using the inspector. Inspect the result, especially when steps can skip. Never assume a playlist or page was selected merely because the run completed.

## Contribute

Fork this project, add a small JSON file here and describe prerequisites, selectors, risks, tested device/API levels and the expected final assertion in your pull request. Validate with `droidlink validate file.json`. Include no private data, account actions, payments, secrets, device IDs or proprietary screenshots. Do not fetch code. Contributions are reviewed in GitHub and ship in the next build after acceptance.

[Extension index](extensions/README.md) · [Format](../docs/workflows.md)
