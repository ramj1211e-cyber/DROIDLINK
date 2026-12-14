# Workflow format v1

UTF-8 JSON. Use the [schema](../schemas/workflow-v1.schema.json) for editor assistance and the CLI for authoritative checks. Files have no executable hooks, includes, URLs, variables or embedded authorizations.

```json
{
  "version": 1,
  "name": "Reset the demo",
  "app": "org.droidlink.demo",
  "steps": [
    {"op":"open"},
    {"op":"tap","target":"label:reset","when":"label:reset"},
    {"op":"wait","ms":300},
    {"op":"assert","target":"text:Ready for input","retries":2}
  ]
}
```

| Operation | Parameters | Result |
| --- | --- | --- |
| open, close | none | Launch an eligible app or force-stop the approved foreground app |
| inspect | none | Read non-password UI nodes of the approved package |
| tap | target **or** points [x,y] | Tap a unique clickable node or fallback pixel |
| swipe | points [x1,y1,x2,y2], ms 50–3000 | Drag in current display pixels. Use for scrolling. |
| text | value | Type 1–120 ASCII letters, numbers, spaces or . _ @ + - into a focused non-password EditText |
| back | none | Android Back. A context change can fail after dispatch. |
| wait | ms 1–30000 | Cancellable delay |
| assert | target | Require exactly one match |
| screenshot | none | Save a full display PNG with local approval |
| diagnose | none | Write app diagnostics, including available crash logs |

Targets are exact, case-sensitive strings. The recorder prefers a unique resource ID (`id:org.example:id/continue`), then a unique content description (`label:Continue`), then exact visible text (`text:Continue`). Labels and text may change with the app language. Check them before replay. Never insert shell commands.

- **Record:** The clickable rectangles at your point must nest strictly. The same control must win at your click and at its center, where Android will receive the tap. **Inspect UI** omits ambiguous centers.
- **Replay:** A saved selector is resolved again in the current layout. A unique ID can follow a moved button even after translation. A missing, duplicated, non-clickable or obstructed target fails the step. DROIDLINK does not guess another label, translate text or fall back to an old pixel.
- **Coordinates:** If no reliable selector exists, the recorder asks before tapping a fixed point (0 to 16384, origin top left). It checks the filtered UI nodes again after approval. Reordering alone is fine. If nodes change, or the recording or session ends during review, the tap is discarded. Nodes do not capture every overlay or visual change, and the check and Android input are not atomic. A saved coordinate stays fixed even if the layout moves.

Optional when is another selector. No match skips the step. Optional retries (0–3) applies only to inspect, assert, screenshot and diagnose. Attempts are separated by 350 ms. Side effects never auto-retry. Set continueOnError to true to proceed after a failure. The overall run still fails. A skipped step is not proof of success. Put an unconditional final assertion in every regression test.

Limits include 128 KiB per import, 100 steps, name length 1–80, selector length up to 240 and 180 seconds total declared delays. Unknown properties, duplicate keys, newer versions and invalid operations fail. Schema checks do not replace runtime limits, device policy or review. Review imported text before use and never place credentials in a file.

Each run produces report.json, updated after each step, plus explicit screenshot and diagnostic artifacts. See [report schema](../schemas/report-v1.schema.json). Preserve the tested APK hash, reviewed flow and report together when filing a reproducible bug. Do not publish private content.

## Preview and run a finite series

In **Automations → Run locally**, review a workflow on a disposable test device and set a start delay (0–14 minutes), count (1–10 runs) and gap (1–300 seconds for repeats, 0 for one run). These choices are local to the current review. They are **not** embedded in the workflow file and do not start a service.

The preview shows the earliest start of each run relative to approval. It counts the initial delay, each gap **after** a completed run, and every unconditional `wait` in the workflow. For example, with a one-minute delay, three runs, ten-second gaps and five seconds of mandatory waits per run, the earliest starts are +60, +75 and +90 seconds. Minimum duration is 95 seconds. Allow extra time for prompts, device actions, retries and conditional waits.

Choose **Review & run** to inspect the approved app, timing and steps. Keep the desktop open. Each action still needs approval. A run must pass before the next one is scheduled; failures, denials, loss of a grant or insufficient session time stop further repeats. The active view shows progress and how many runs remain. Returning to Automations restores the active view, not a second run.

- **Cancel series** interrupts the series without revoking the session. During an approval prompt, choose **Deny** to stop. **Stop (Esc)** revokes the session. Neither can undo an Android action already dispatched.
- Each started run has a separate local report under **Reports**. Cancellation before the first run creates none; cancelling during a gap preserves earlier reports. A stopped run is not a pass.
- In .NET, `RunSchedule.Preview(flow)` calculates the bounds without a device. `RunWithProgress` reports waiting, running, saved reports and insufficient-time stops. The existing `Run` API remains available. Check both the returned count and each report's `Passed` value. No schedule automatically renews a grant.
