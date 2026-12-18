# Security and privacy

Read the [threat model](daybyday-threat-model.md) and [recovery guide](../operations/recovery.md). The implementation focuses on protecting data at rest. Use a strong passphrase unique to the vault, separate from your system password. Prefer a long random passphrase from a password manager. DayByDay accepts 16 to 256 characters with at least six distinct characters and no control characters. The setup code and recovery material are random and independent of the passphrase.

```mermaid
stateDiagram-v2
  [*] --> Locked
  Locked --> Unlocked : setup code + passphrase + kit check
  Locked --> Unlocked : passphrase + registered factor
  Unlocked --> Unlocked : human activity before the absolute deadline
  Unlocked --> Locked : manual lock, expiry, credential change or restart
  Locked --> Locked : scheduled runs queued and encrypted backups taken
```

## Keys and sessions

- **First use.** The guided installer and `./daybyday setup-code` can [replace a lost setup code](../operations/README.md#replace-a-lost-setup-code) in a private terminal. The operator must confirm, present the matching recovery key file and reach the uninitialized app over local HTTPS. Only the SHA-256 digest of the new random code is persisted. The server independently verifies the code and key and enforces a single owner.
- **Key derivation.** The application's [version 1 derivation](../../dotnet/DayByDay.Security.Common.Domain/Crypto.cs) uses Argon2id with a random 16-byte salt, 64 MiB of memory, three iterations and a parallelism of two. The host allows one credential attempt at a time. After a failure it applies an exponential delay of up to 60 seconds. This limit lives in memory. Successfully unwrapping the random 256-bit data key authenticates the passphrase. The server stores no independent passphrase hash. Measure memory and latency on the target machine before tuning a future version. See [OWASP Password Storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html).
- **Envelope and content.** The machine secret authenticates the owner envelope with a MAC. The passphrase-derived key and the recovery kit key wrap the same data key independently. AES-256-GCM uses a random 96-bit nonce, a 128-bit tag and versioned context bound to the purpose, UUID and revision as applicable. The text fields of an item form one encrypted document. A passphrase change generates a new salt and conditionally replaces the envelope. [Rotating the data key](../operations/recovery.md#rotate-the-data-key-offline) is a separate offline operation. Reusing a compromised kit leaves its recovery key usable. See [OWASP Cryptographic Storage](https://cheatsheetseries.owasp.org/cheatsheets/Cryptographic_Storage_Cheat_Sheet.html).
- **Recovery.** Enter the contents of the kit's `key` file once on the setup screen to test the envelope. Never send `identity` to the web interface. During a restore, the CLI takes a local kit path, authenticates the backup and tests the key. Promotion requires a new passphrase. Store the kit in a private folder of your choice. A single disk failure could destroy both the installation and a kit stored on that disk. Consider keeping another protected copy in an independent location. A passphrase alone cannot decrypt an age file.
- **Sessions.** Each unlock replaces the previous session and cancels its execution token. The `__Host-Day` and `__Host-Anti` cookies use `Secure`, `HttpOnly`, `SameSite=Strict` and `Path=/`. The server checks both the double-submit CSRF token and the exact origin. The idle timeout defaults to five minutes and can be set from 1 to 60 minutes. The absolute limit is eight hours. Only the activity endpoint refreshes the idle deadline. The API checks expiration on every protected request. The watchdog also checks when no browser is open. See [OWASP Session Management](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html).
- **Locking.** Locking clears the active key buffer and requests cancellation of current requests and connections. It cannot erase managed strings, browser memory or committed effects. Private content has no autonomous access grant while locked. Keep the local configuration files private and protect their integrity. The machine secret authenticates protected state. An attacker can still delete or reorder records or restore complete old versions. The system has no trusted monotonic counter outside the database.

## What remains visible

| Surface | Visible while locked | Protected or excluded | Residual risk |
|---|---|---|---|
| `security.owner` | Existence, revision, salt, timeout and envelope sizes | Data key and sentinel. The machine key protects factor metadata. | Offline passphrase guesses and rollback to an old version |
| `security.mcp_grants` and audit | Grant row presence, access events, action, correlation and outcome | The machine key protects the key ID, digest, scopes and timestamps. The application stores no plaintext key. Backups exclude the grant. | Frequency and timing of access. A client holding an active key can exercise its permissions when the vault is unlocked. |
| `planning.items`, history and outbox | UUID, version, creation time, relationships and size | The encrypted document contains title, note, tags, list, type, priority, status, business dates and recurrence. The outbox carries no content. | Record count and editing patterns |
| `automation.routines` | UUID, version and size | The machine key protects scheduling and progress. The data key protects the name and snapshot. | Access to local configuration can reveal schedules and routine types |
| `automation.runs` | IDs, scheduled and completion times, status | The machine key protects the ticket. The data key protects the result and revisions pending approval. | Routine patterns. Operational status alone cannot prove an effect occurred. |
| `operations` | UUID, times, size, status and sanitized error | Paths are configured locally. Keys stay outside the database. | Work frequency and volume |
| Backup folder | ID, time, versions, recipient hash, size and signature | age encrypts the entire archive. The tool checks integrity before opening it. | Loss of availability and copying of earlier files |
| Browser and diagnostics | Time zone preference, codes, IDs, maintenance results and counts | No records in Web Storage, OS notifications or SignalR messages. The unlocked browser sees plaintext. | Hostile extension or exposed local session |
| Providers | Encrypted ChatGPT registration and local receipt files in a separate directory | Tokens are transient. The host does not restore provider access. | Provider-visible data after authentication and an explicit CLI operation |
| Optional Cloudflare Tunnel | Public hostname, connector state and request metadata. The installation stores the connector token in a private file. | Cloudflare can see the MCP Bearer key and contents in transit. The private listener rejects cookies and all routes except the exact MCP POST. | A compromised account or token can redirect traffic. Configure a tunnel only if you trust Cloudflare and the account administrators. |

Archiving is reversible. Individual items, revisions, run receipts and audit records have no permanent purge operation yet. The publisher consumes outbox entries after broadcast. When removing an installation, account separately for the volume, configuration, kit, local backup pairs and remote copies. Database removal leaves older backups intact.

## MCP clients

Creating a new vault automatically issues an [MCP key for today's counts](../integrations/mcp.md#first-vault-key) with no automatic expiry. The browser shows the key once. If you lose the setup response, replace the key in Settings. Revoke an unused key promptly.

Use **Settings → MCP access** to issue, replace or revoke the single active key. Each change requires the owner's session and passphrase. The [grant store](../../dotnet/DayByDay.Security.Common.Persistence/Stores/McpGrantStore.cs) protects the SHA-256 digest of a random 256-bit secret, checks the active grant on each request and rejects stale changes. Locking blocks use of the key until the next unlock. Revoke the key to stop future access.

Review [scope effects](../integrations/mcp.md#permission-scopes) before granting a client access. Planning reads can expose private notes. Write scopes can change records, schedules and runs without another passphrase prompt. The client can retain or forward any data it receives. Check its credential storage and data handling. Backups exclude the active grant, and offline data key rotation revokes it.

The [optional remote endpoint](../integrations/cloudflare-tunnel.md) uses the same MCP key as the local endpoint. Enabling it can make an existing key usable remotely. Review that key's permissions before publishing a route. Keep the Cloudflare tunnel token separate from client credentials. Disabling the connector preserves local MCP access. For suspected exposure, follow the [revocation procedure](../integrations/cloudflare-tunnel.md#disable-replace-or-recover-access).
