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

Targets are exact case-sensitive strings with id:, label: (content description) or text:. Example: `id:org.example:id/continue`. Never insert shell commands. Coordinates range from 0 to 16384, origin top left. Prefer an ID or unique label to text and pixels. Ambiguous selectors fail. When recording a tap, DROIDLINK uses the innermost clickable element only if its bounds and selector identify it unambiguously. For overlapping targets or duplicate selectors, it asks before recording a coordinate instead of guessing. If the device session changes during review, the tap is discarded. Text and accessibility trees are app-dependent.

Optional when is another selector. No match skips the step. Optional retries (0–3) applies only to inspect, assert, screenshot and diagnose. Attempts are separated by 350 ms. Side effects never auto-retry. Set continueOnError to true to proceed after a failure. The overall run still fails. A skipped step is not proof of success. Put an unconditional final assertion in every regression test.

Limits include 128 KiB per import, 100 steps, name length 1–80, selector length up to 240 and 180 seconds total declared delays. Unknown properties, duplicate keys, newer versions and invalid operations fail. Schema checks do not replace runtime limits, device policy or review. Review imported text before use and never place credentials in a file.

Each run produces report.json, updated after each step, plus explicit screenshot and diagnostic artifacts. See [report schema](../schemas/report-v1.schema.json). Preserve the tested APK hash, reviewed flow and report together when filing a reproducible bug. Do not publish private content.
