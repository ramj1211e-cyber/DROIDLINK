# Wireless recovery test matrix · Android 11+

This is a test plan for the **source build**, not a list of supported phones. A passing fixture, USB run or emulator run does not verify physical pairing. Record a hardware result only after observing that case on the test phone.

## First, reproduce without a phone

From a trusted checkout with the [.NET 10 SDK and PowerShell 7.2+](build.md):

```powershell
pwsh -NoProfile -File ./scripts/check.ps1
pwsh -NoProfile -File ./scripts/wireless-check.ps1
```

The second command runs the built CLI against the test executable in a temporary SDK directory. It takes no device or network arguments. The CLI has an empty search path and both SDK variables point at that directory. The fixture accepts only specific simulated commands and stores command initials, not arguments or input. It checks:

- Separate pairing and connection ports, a code via stdin, rejection of malformed input before starting ADB, mismatched acknowledgements and redaction of an expired code in diagnostics.
- Old port and mDNS rows before a new endpoint appears, a permanently stale list, conflicting transport IDs, and a change from offline to unauthorized. One connection request, no pairing retries.
- `info` before and after a simulated transport ID reassignment. A different serial at the first check prevents metadata queries. A different serial at the final check or a failed ADB command discards the result.

This is not an atomic identity check. A short outage between observations, or a replacement with the same visible identifiers, can go undetected. Never use an address alone to identify a phone.

## Physical setup · owner present

- Use one **dedicated, authorized test phone** with no personal data, the offline `org.droidlink.demo` already installed, and a Windows test PC. Device selection reads local device information and installed user package names. Keep other phones, emulators, USB debugging connections and competing ADB clients out of this run.
- Use two trusted, isolated private Wi-Fi networks A and B with no route between them. The tester controls both. If B is unavailable, mark W5 and W6 **blocked**. For W7, start a new local session on A instead. Do not discover endpoints by scanning or trying old addresses.
- Record the source commit and Platform Tools version locally. Launch the same build each time, for example `dotnet run -c Release --no-build --project src/Desktop` after the checks above. Use [Setup guide](install.md#wireless-debugging). Leave agent access, preview, recording, automation and mirroring off. Never use screenshots or logs as evidence here.
- Only the owner changes networks, enters a pairing code, approves the test PC or forgets its pairing. These changes can interrupt other debugging sessions. Start with an unpaired test PC. Do not remove an existing personal pairing. Stop at any unexpected prompt, unrecognized device, ambiguous selection or network.

## Run one row at a time

**Local session** below means: verify the current address and port on the phone, select that exact ready device under **Devices**, choose only `org.droidlink.demo`, then **Start local session**. Observe the session label; no app action is needed. A ready ADB connection is not a DROIDLINK session.

| ID | Owner action | Expected observation |
| --- | --- | --- |
| W1 · Pair | On A, open Android's Wireless debugging pairing-code dialog. In Setup guide, enter its pairing address and temporary six digits once. | Pair succeeds and the code field clears. The desktop remains locked. ADB may list a device automatically. |
| W2 · Connect | Return to Android's main Wireless debugging screen. Use its **connection** address, not the pairing dialog's port. Click **Connect** once. | Only one ready transport at that exact endpoint can confirm success. No device selection or session is restored. An mDNS name alone is insufficient. |
| W3 · Local revoke | Start a local session. Focus the desktop and press **Esc**. | Session label returns to **Locked**. The device may remain selected and Android may still remember the PC. Refresh does not grant access. |
| W4 · Restart | Start a new local session. Close the desktop, then reopen the same build. | The desktop starts locked with no selected phone, even if the device is already listed. |
| W5 · Lose A | Start a fresh local session on A. Move only the phone to B. Keep the PC on A until the loss is observable. | After a refresh observes the missing, changed or unusable transport, access is revoked and selection clears. **Wi-Fi session ended** appears. |
| W6 · Recover on B | Move the PC to B. The owner checks whether Wireless debugging is enabled and verifies the new endpoint on the phone. Refresh before reconnecting. Use the current connection port if needed. | Even if ADB reconnects itself, the desktop stays locked with no wireless selection. If Android needs fresh pairing, repeat W1 manually on B. Repeat W2 and explicitly start a new local session. |
| W7 · Forget host | With that session active, the owner forgets **only** the test PC under Android's paired devices. Observe the device list without sending input. | Once the transport becomes unusable, the desktop revokes the session and clears selection. Record separately if Android keeps an existing connection alive. |
| W8 · Verify revocation | After confirming loss and removal of the test PC, attempt **Connect** once at the currently displayed endpoint without pairing again. Do not approve any new request. | No ready authorized connection, no restored selection or session. Stop if the forgotten PC still connects. Mark a timeout or generic connection error **blocked**. Only an explicit authorization refusal proves revocation. |

For W5 and W7 allow up to 30 seconds for an observation, **not** a promised disconnect deadline. If no loss is observable, press **Esc**, record **blocked** and do not infer a pass. If a loss was observed but the grant survived, mark **fail**, stop and close DROIDLINK. On exit, stop all local sessions, remove only the test pairing if still present and restore the test devices' original network and debugging settings.

## Minimal evidence to share

Run separately on Android 11–12, 13–14 and 15+ when available. Repeat on another manufacturer's test device before drawing cross-OEM conclusions. Use a fresh anonymous slot per run; leave untested cells blank. Use **P** (pass), **F** (fail), **B** (blocked). For a blocked step, do not mark dependent cases passed. A changed port is not required: record only `same`, `changed` or `unknown`.

| Slot | Android major | Commit / Tools version | Port changed? | W1 | W2 | W3 | W4 | W5 | W6 | W7 | W8 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A | | | | | | | | | | | |
| B | | | | | | | | | | | |
| C | | | | | | | | | | | |

For exceptions, add the case ID and a short category such as `offline`, `unauthorized`, `mDNS only`, `still connected`, `grant survived` or `network unavailable`. Never publish codes, addresses, ports, network names, serials, device names, fingerprints, account names, installed apps, raw output, captures or reports. Report unexpected retained access through the [security process](../SECURITY.md), not a public issue.
