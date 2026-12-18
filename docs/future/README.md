# Remaining work

## Before using personal data

1. Repeat the Docker Desktop for Linux rehearsal on native Docker Engine and macOS. Check private permissions, UID and GID mapping, loopback isolation from another machine, outbound access restrictions and volume persistence after recreation. The current profile rejects rootless remapping. ARM64 hardware still needs validation. The application has no general outbound firewall.
2. Test recovery between Linux and macOS with an [encrypted kit](../operations/README.md#encrypted-recovery-kits) on physical FAT32 and exFAT USB drives, without access to the original installation. Measure with a representative data volume and simulate an actual full disk and abrupt shutdown. Retention supports simulation only. Promotion requires a fresh destination and cannot replace an installation in place.
3. Calibrate Argon2id on the target machine and review machine keys and rollback protection. Define selective deletion and retention policies for history and audit records. Keep routines that use secrets from running while the vault is locked.
4. Test accessibility with a screen reader and browser zoom, system sleep, physical security keys and tab expiry in real browsers. The virtual authenticator covers the protocol. The owner's hardware still needs a hands-on test.

## Product and integrations

- **Scheduling.** The scheduler offers three templates. It has no arbitrary step editor, autonomous grants, distributed renewal or automatic retries of external effects. History shows a summary per run. Add a timeline with effort and attempts per step, support recurrence exceptions in series projections and review page limits.
- **Google Tasks and Calendar.** Exercise browser consent, refresh, recurrence exceptions and conflicting edits with a dedicated Google test account. The native Tasks API stores due dates without times. Secondary calendars and importing historical local planning records remain outside this release.
- **OneDrive.** Validate with an authorized account, persist the confirmed folder and queue, support uploads from the web interface and handle backups larger than 128 MiB. There is no automatic cloud operation.
- **ChatGPT.** Test an eligible account, session renewal, per-task model catalogues, budgets, retention and model selection in the UI. The suggestion command uses only a synthetic example. Events, MCP and tasks trigger no AI calls.
- **MCP.** Verify [client compatibility](../integrations/mcp.md) with synthetic records. Review handling of denied requests, interrupted writes and JSON-RPC errors in audit records. MCP OAuth is unavailable. Live routing, reconnection and remote client compatibility through the [optional Cloudflare Tunnel](../integrations/cloudflare-tunnel.md) remain unverified. Keep public activation separate from automated tests.
- **Architecture.** Tests check dependencies, contracts, handler registration, EF queries, UTC usage and telemetry placement. Extend reviews of generated SQL and indirect query side effects. Rehearse an upgrade from an earlier backup format when the first change to a compatibility marker is proposed.
