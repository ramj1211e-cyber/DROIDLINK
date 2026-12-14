# Developer test approval status

In **Autonomy** / **Autonomie**, a matching MCP connection label means only that the connection is still open. It does not grant access. Check the connection, APK digest, ordered steps and time limit in the review. The **Approve plan** / **Plan freigeben** button is for that single run, not a single action. Existing permissions are not replaced while you are reviewing.

During a run the desktop shows the selected connection, steps used, time left and expiry. A refusal for a different connection does not revoke the approved one. **Stop and revoke** or **Esc** in the focused window ends the session. A closed connection, expiry or early stop also leaves the plan locked. The end notice contains only the outcome and local time, not the previous app or connection. It is not saved or used to resume a run.

## Offline Windows check

Run at the repository root with the .NET 10 SDK and WPF:

```powershell
$out = Join-Path (Get-Location) ("artifacts/consent-" + [guid]::NewGuid().ToString("N"))
dotnet run -c Debug --project scripts/consent-check -- --verify emulator-0000 $out
```

The check requires a fresh Debug profile, an isolated named pipe and the repository's existing synthetic Counter responder. The serial is a placeholder for profile isolation. The test never shows the main window, starts an Android tool, uses a real device or connects to the user's running desktop.

The English and German checks exercise the actual Autonomy controls, review denial, countdown, status for a second local connection, emergency stop, expiry, out-of-order rejection and disconnect. Fresh synthetic grants exercise active and stopped views separately. The check never clicks the approval button. Final-step result classification is tested with synthetic replies; it does not run an Android workflow. Physical input, screen-reader announcements and the live APK picker are outside this check.
