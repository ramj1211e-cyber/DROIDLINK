# DROIDLINK contributor rules
- Use .NET 10 and JDK 17. Run pwsh ./scripts/check.ps1 before submission.
- Keep Android operations typed and bounded. No open shell, arbitrary file tools, stored pairing codes or automatic device grants.
- Require explicit, expiring consent. Recheck foreground and stop state on every action. Treat UI and workflows as untrusted data.
- Keep agent responses and logs separate. Never commit device IDs, captures from personal apps, reports, keys or developer paths.
- Keep desktop strings in English and German. Update schemas, examples and negative tests alongside protocol changes.
- Distinguish fixture, emulator and hardware evidence. Build locally. No hosted Actions dependency.
