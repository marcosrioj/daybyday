# DayByDay threat model

## Scope and assumptions

One person uses a local Linux or macOS workstation. Google Tasks and Calendar store planning records. The optional [Cloudflare Tunnel](../integrations/cloudflare-tunnel.md) has separate MCP and Access-protected browser listeners. The browser route requires a verified application token and a local vault login.

## Components and boundaries

```mermaid
flowchart LR
  Browser -->|HTTPS cookie and CSRF| Host
  Client[Local MCP client] -->|HTTPS Bearer| Host
  Remote[Optional remote MCP client] -->|HTTPS Bearer| Cloudflare
  RemoteBrowser[Remote browser] -->|HTTPS and Access| Cloudflare
  Cloudflare -->|Encrypted tunnel| Connector[cloudflared in Compose]
  Host -->|OAuth and HTTPS| Google[Tasks and Calendar]
  Connector -->|Private MCP or Access-protected web listener| Host
  Host -->|SCRAM dayapp| DB
  LocalClient[Local database client] -->|loopback and SCRAM| DB
  DB -->|dump by daybackup| Backup
  Backup -->|age and signature| Folder
  Folder -->|read-only| RestoreDrill
  Kit[Encrypted recovery kit] -->|recovery.dby| CLI
  Owner -->|kit passphrase| CLI
  CLI -->|age identity and verification key| RestoreDrill
  CLI -->|vault recovery key| Verifier
  RestoreDrill --> IsolatedDatabase
  Verifier --> IsolatedDatabase
```

## Priority threats

| Entry point and abuse                                                                                                 | Likelihood / impact             | Priority and controls to check                                                                                                                                                                                                                                                                                                                                              |
| --------------------------------------------------------------------------------------------------------------------- | ------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A hostile page tries to register the owner, capture a session or edit a task                                          | High on a shared browser / high | Critical. Bind to loopback. Enforce Host, Origin, CSRF and local setup code checks in DayByDay.Api.Host and the session feature. Enforce owner uniqueness in the database.                                                                                                                                                                                                  |
| Another person views a tab or reuses a cookie                                                                         | Medium / high                   | High. Check server-side lock, deadlines, request cancellation, CSP and cleanup of browser state. An open screen exposes content.                                                                                                                                                                                                                                            |
| An attacker steals a disk or backup and guesses the vault passphrase                                                  | Medium / high                   | High. Verify Argon2id, authenticated envelope encryption and age. The vault passphrase alone cannot decrypt a backup.                                                                                                                                                                                                                                                       |
| Someone copies or alters a kit on a local or USB drive                                                                | Medium / high                   | High. Check [scrypt and authenticated encryption](README.md#keys-and-sessions) and reject tampered files. Copying the encrypted file allows offline guesses. An unlocked kit or a legacy plaintext kit and the matching backup allow recovery without the original vault passphrase.                                                                                        |
| A local process uses a stolen database password or a user edits records directly                                      | Medium / high                   | High. Check both [PostgreSQL ports](../operations/README.md#connect-to-postgresql-with-dbeaver) bind only to `127.0.0.1`. Require SCRAM and protect the credential file. The `dayapp` role can read metadata and change records even when the vault is locked.                                                                                                              |
| A compromised database swaps fields, authorization or a cron expression, or the backup folder supplies a hostile dump | Medium / high                   | High. Authenticate context and revision, sign manifests and run isolated drills without external effects. Detecting a full rollback requires an independent, current reference.                                                                                                                                                                                             |
| An extension, hostile prompt or client with a stolen MCP key reads run metadata or changes a schedule                 | Medium / high                   | High. Require an unlocked vault, validate the active grant and scope on each call, filter discovery and audit requests. The initial daily status key has no automatic expiry. Revoke it if unused. Use short expiries for additional permissions, separate read and write scopes, and require client approval before changes. Keep proposal decisions in the web interface. |
| A public request targets local-only routes                                                                            | Medium when enabled / high      | High. Keep both ports private. Check the exact host, HTTPS forwarding, signed Access JWT, owner policy and session. Permit only the designated web routes on 8082. Limit 8081 to MCP.                                                                                                                                                                                       |
| A compromised Cloudflare account or stolen tunnel token redirects traffic or connects a rogue replica                 | Low when enabled / high         | High. Restrict account administrators, protect the token file, use a dedicated route and disable unused tunnels. On suspected exposure, rotate the token, disconnect replicas and revoke the MCP key.                                                                                                                                                                       |
| A crash follows an effect, the disk fills or a local actor denies service                                             | High / medium                   | High. Enforce uniqueness, transactions and limits. Preserve the previous backup and reconcile uncertain external effects.                                                                                                                                                                                                                                                   |
| A dependency or build tool has been tampered with                                                                     | Low / high                      | High. Review lockfiles, hashes, privileges and images before release.                                                                                                                                                                                                                                                                                                       |

## Google credentials

Google stores task and event content. The app holds an [encrypted offline grant](../integrations/google-calendar.md) in a private writable directory. A copied grant plus the machine key can expose calendars and tasks. Limit host access, keep tokens out of logs and backups, and revoke grants after a suspected compromise. The API accepts the OAuth exchange only from an unlocked localhost session with PKCE, single-use state and CSRF protection. Review Google sharing and invitation settings before editing events.

## Limits and review

The live installation maps both `127.0.0.1:5432` and `127.0.0.1:15432` to the same database. Other processes on this computer can attempt authentication. The local PostgreSQL connection has no TLS. Keep database access off the tunnel and avoid forwarding these ports. Offline maintenance and recovery must preserve database isolation.

Control of the Docker daemon or root access can expose keys in use and allow program replacement. Malware in the user session and extensions with page access can capture input and visible data. Use a dedicated system account, screen locking, updates and FileVault or LUKS on the workstation's system disk. The kit drive requires no volume encryption. Rootless Docker is appropriate only where compatible. The current [installation profile](../operations/README.md#prepare-the-machine) rejects rootless UID remapping.

Remote MCP requires trust in Cloudflare, the Cloudflare account administrators and the client. Cloudflare [terminates client TLS](https://developers.cloudflare.com/ssl/get-started/) and can inspect the Bearer credential and content. The connector shares a Docker network with the app and can reach its HTTPS port internally. The [ingress checks](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) reject forwarded traffic on that listener even if a route overrides the Host header. Header checks protect against misrouting. They cannot establish the identity of a compromised connector or local administrator. Forwarding headers never replace the MCP key and unlocked vault checks.

The system cannot recover from simultaneous destruction of all copies or loss of every key. Recheck middleware, cryptography, deserialization, EF migration operations, generated SQL, [deployment permissions](../../devops/local/docker/permissions.sql), bootstrap and recovery scripts whenever they change.
