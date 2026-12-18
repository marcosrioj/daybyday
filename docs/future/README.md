# Remaining work

See the [verification record](../verification.md) before claiming these checks.

- Complete live [Google authorization](../integrations/google-calendar.md) with the owner's Web client. Check token renewal, grant revocation, calendar occurrence changes and native task edits using disposable records. Review publishing status before relying on long-running jobs.
- Test the chosen external client with its own scoped MCP key. Confirm its secret storage, discovery, details, failed requests and revocation. A public 401 challenge validates routing only.
- Validate Docker Desktop on macOS, retention requirements for plaintext exports and activity, recovery with a realistic collection, and keyboard and screen-reader use on real devices.
- Measure tag aggregation and literal answer search on a large question collection. Check how the chosen client handles conflicting answers and whether it records the question ID and version in decisions.
- Measure history queries and Google pagination under sustained automation. Treat an incomplete activity as uncertain and reconcile it with the provider.
