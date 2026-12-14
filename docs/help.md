# FAQ and troubleshooting

**Does DROIDLINK need an account or paid AI?** No. Control, workflows and reports run locally. A model is optional. Your own provider may charge for use and receive data you approve.

**Can I test a game?** Use your own app or a game you have permission to test. A canvas may expose no UI nodes. Use manual preview, fixed test coordinates and local screenshots. Never bypass app restrictions or anti-cheat systems.

**Nothing appears under Devices.** Select platform-tools/adb.exe under Settings. Run the same executable with devices -l. Try a data cable, OEM driver, unlocked screen and a verified debugging prompt. Do not authorize an unknown computer. Avoid competing SDK versions.

**Wireless pairing succeeds but the connection fails.** Pairing and connection ports differ. Re-read the main Wireless debugging screen. Check that both devices are on the same private LAN. Guest networks may isolate clients. Use USB when pairing is unavailable.

**Wi-Fi appears connected but DROIDLINK says it is not ready.** Check the exact IP and connection port on the phone. A different port, an offline or unauthorized row, ambiguous transport IDs or only an mDNS name cannot confirm that endpoint. DROIDLINK checks the local device list up to five times within a five-second verification window; it does not scan your network or repeat pairing. Open **Devices**, refresh and verify the intended test device before selecting it. Never grant access based on a remembered IP alone.

**No UI or unexpected foreground.** Inspect the phone. A lock, keyboard overlay, permission dialog, another window or an app transition can block access. Resolve it yourself. UI Automator needs an accessible, stable screen. A protected surface may appear blank. DROIDLINK does not bypass this.

**Text fails.** Tap a visible, non-password EditText first. Use ASCII test data. Some OEMs restrict input injection. Do not disable device protection for a test.

**The APK won't install.** Verify its source, signing key, version code and target architecture. Android prevents conflicting signatures and most downgrades. Release and locally generated test keys may differ. Use a fresh emulator if needed. No automatic uninstall.

**Codex reports no grant.** Start one desktop instance under the same Windows account. Start a session and grant the needed permissions under Agents. Verify the absolute CLI path and restart your client. For the source build publish the CLI first. Use a tool timeout of at least 90 seconds for interactive approvals.

**No crash stack.** Android log buffers rotate. Some vendors hide exit information, omit numeric UIDs or restrict access. Capture a report soon after reproduction. When isolation is unavailable, the tool omits logs or blocks collection.

**Can I run it overnight?** Desktop scheduling supports a delayed start during an active session. General automation needs attended approval. Use a fresh isolated emulator and the restricted Lab flow for repeated unattended checks. There is no background job service.

**What is supported?** See [verification](verification.md). For new issues include versions, sanitized reproduction steps and whether the target was an emulator or hardware. Never attach raw personal screenshots.
