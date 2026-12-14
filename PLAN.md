# Delivery gates
Progress is recorded here and in the Git history. Release evidence belongs in docs/verification.md.

- [x] Establish ownership, licensing and local toolchain. Select Windows desktop, portable .NET core and SDK-based Android builds.
- [x] Compile and sign an offline Android fixture. Confirm device discovery, scoped installation and registration.
- [x] Implement the shared session, policy, cancellation and structured Android operations. Test denial paths.
- [x] Verify record, review, replay, conditions, reports and diagnostics.
- [x] Exercise the stdio MCP interface with Codex. Validate CLI and SDK independently.
- [x] Inspect Windows desktop and review compact, light and dark layouts.
- [x] Verify optional mobile approval state and validate the example library.
- [x] Build installer, validate clean extraction and document release limits.
- [x] Confirm the public 0.1.0 release assets by SHA-256 and hosted Pages deployment by HTTP.
- [x] Add provenance checks after the clean checkout audit found stale assembly revision metadata.

GitHub Actions is unavailable to the maintainer. The release gate is a local script. No VPS or continuous remote access is required.
