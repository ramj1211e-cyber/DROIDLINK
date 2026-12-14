# Architecture and decisions

```text
Codex / MCP client ── stdio ── droidlink mcp ─ current-user pipe ┐
                                                                 │
WPF desktop ─── user selection + session + review ────────────────┘
                          │
Trusted CLI or SDK ─── own session ─── shared policy and flow runner
                                            │
                                 typed Android operations
                                            │
                           adb -t transport_id ... → Android
                                            │
                          optional Mobile approval challenge
```

## Decisions

1. **One .NET 10 core.** Windows is the tested desktop. WPF provides native rendering, PNG handling and dialogs without an embedded browser or downloaded JavaScript. The CLI and core target portable .NET. Other OSes require verification before distribution. The small dependency surface trades away a shared macOS GUI.
2. **No resident network service.** Desktop listens on a Windows current-user named pipe. Each request is length-prefixed UTF-8 JSON. MCP uses a separate newline-delimited stdio adapter. Its desktop grant is shared by local clients. The standalone Lab mode uses a short process-local session. No user registration or model provider is involved.
3. **Typed Android boundary.** Platform Tools is supplied by the user. Commands are fixed argument vectors with transport IDs, timeouts, output limits and cancellation. Android shell still parses its command, so package names, components, UIDs, coordinates and input values are restricted. No agent-provided file path reaches install. UI Automator dumps are parsed with DTDs prohibited, no resolver, bounded size and app filtering. Selectors resolve at execution time.
4. **Deliberate consent.** Normal replay and agents request each operation. Device selection is separate from granting an agent. Clock expiry and Stop cancel a session. The Lab shortcut checks a locally trusted installed base APK hash and only accepts a subset of steps. ADB cannot provide an atomic check-and-tap primitive. A foreground change between observations remains possible. Prefer disposable devices.
5. **No database migration.** Versioned JSON plans and per-run folders are portable and easy to review. Local settings, activity and install records are ordinary files under LocalAppData with OS account access. No encryption or automatic upload. Activity rotates, install history and reports need manual retention.
6. **Optional integrations.** scrcpy is launched as a separate desktop-only device-wide process. Mobile uses an explicit Android intent and a restricted provider queried by the ADB shell UID. Approval is volatile and nonce-bound. No accessibility service, always-on listener or network permission.
7. **Local delivery.** PowerShell builds, checks and packages. GitHub hosts public files and releases. Static docs require no Jekyll or server logic. No custom GitHub Actions workflow or VPS.

## Sources reviewed

[ADB](https://developer.android.com/tools/adb), [UI Automator](https://developer.android.com/training/testing/other-components/ui-automator), [Android emulator acceleration](https://developer.android.com/studio/run/emulator-acceleration), [scrcpy](https://github.com/Genymobile/scrcpy), [WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/), [MCP specification](https://modelcontextprotocol.io/specification/2025-11-25), [Codex](https://developers.openai.com/codex/mcp/), [GitHub Pages](https://docs.github.com/en/pages/getting-started-with-github-pages/configuring-a-publishing-source-for-your-github-pages-site).
