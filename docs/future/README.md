# Remaining work

See the [verification record](../verification.md) before claiming these checks.

- Rehearse [Google authorization](../integrations/google-calendar.md), [schedule consent](../integrations/google-calendar.md#check-task-schedules), token renewal and grant revocation with a disposable account. The installed read-only check covered linked repeats and the next week. Use disposable records to check weekly series across daylight saving changes, edits to one occurrence, native subtasks, scheduled dates and deadlines. Compare links and available dates before and after [day completion](../integrations/google-calendar.md#verify-the-next-task-before-completing-this-day), including count limits and any extra native occurrence after a date-only copy. Verify the private calendar marker and reopen one exception without changing adjacent instances. Review publishing status before relying on long-running jobs.
- Test the chosen external client at the [public root](../integrations/cloudflare-tunnel.md#give-a-client-access) with its scoped MCP key. Verify name resolution on the client's network. Confirm its secret storage, discovery, details, failed requests and revocation. A public 401 challenge validates routing only.
- Validate Docker Desktop on macOS, retention requirements for plaintext exports and activity, recovery with a realistic collection, and keyboard and screen-reader use on real devices.
- Measure tag aggregation and literal answer search on a large question collection. Check how the chosen client handles conflicting answers and whether it records the question ID and version in decisions.
- Measure history queries and Google pagination under sustained automation. Treat an incomplete activity as uncertain and reconcile it with the provider.
