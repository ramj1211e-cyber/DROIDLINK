# Delivery gates
Progress is recorded here and in the Git history. Release evidence belongs in docs/verification.md.

- [x] Establish ownership, licensing and local toolchain. Select Windows desktop, portable .NET core and SDK-based Android builds.
- [ ] Compile and sign an offline Android fixture. Confirm device discovery, scoped installation and registration.
- [ ] Implement the shared session, policy, cancellation and structured Android operations. Test denial paths.
- [ ] Verify record, review, replay, conditions, reports and diagnostics.
- [ ] Exercise the stdio MCP interface with Codex. Validate CLI and SDK independently.
- [ ] Inspect desktop layouts, connection guide, manual control, lab and permission prompts.
- [ ] Verify optional mobile interlock and example library.
- [ ] Build installer, validate clean extraction, document release limits and publish static site and sources.

GitHub Actions is unavailable to the maintainer. The release gate is a local script. No VPS or continuous remote access is required.
