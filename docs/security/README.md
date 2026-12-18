# Security and privacy

DayByDay opens at [https://localhost:7443/](https://localhost:7443/) without an application login. Anyone who can use this computer's local interface can view or change data, connect or disconnect Google, and manage MCP keys. Use this release on a trusted, single-user computer. Lock the operating system when leaving it unattended. See the [threat model](daybyday-threat-model.md) before enabling integrations.

## Local browser access

The [Compose configuration](../../devops/local/docker/compose.yml) publishes HTTPS on IPv4 loopback only. Keep Docker current and the binding at `127.0.0.1:7443`. Docker documents [loopback port exposure on releases before 28](https://docs.docker.com/engine/network/port-publishing/). Trust the local certificate using the [installation guide](../operations/README.md). Avoid browser certificate exceptions, LAN bindings, reverse proxies and port forwarding.

The [request middleware](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) checks HTTPS and the exact `localhost:7443` authority. The [ingress checks](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) reject forwarding and Cloudflare headers on local HTTPS. Browser writes require the exact HTTPS origin and a matching `X-CSRF` token from `GET /api/session`. The `__Host-Anti` cookie is Secure, HttpOnly, SameSite Strict and scoped to the root path. These [CSRF controls](https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html) protect browser interactions. Local programs can obtain their own anti-forgery token and make requests.

The [Google callback](../integrations/google-calendar.md) accepts a top-level navigation with a short-lived SameSite Lax cookie. The server checks the initiating browser, one-time state, PKCE, signed identity, nonce and configured Gmail address before saving a provider grant. The [optional schedule reader](../integrations/google-calendar.md#check-task-schedules) uses its own client and read-only grant. The primary grant must still identify the same subject, even when a schedule access token is cached. Disconnect removes both grants. No Google or DayByDay login is required to use the rest of the local interface.

## What remains visible

| Location                         | Sensitive material                                                                                       | Protection                                                                                                                                                   |
| -------------------------------- | -------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `DAY_HOME/app`                   | Permitted Gmail address, local certificate and TLS private key                                           | Private host directory mounted read-only into the app.                                                                                                       |
| `DAY_HOME/google`                | Web client IDs and secrets, account identifiers and refresh tokens                                       | Private writable bind mount. The [grant store](../../dotnet/DayByDay.Api.Host/Configuration/GoogleGrantStore.cs) checks owner-only files.                    |
| `DAY_HOME/mcp`                   | Current Bearer key and its scopes                                                                        | Private writable bind mount. The [key store](../../dotnet/DayByDay.Security.Business.Session/Activity/McpKeyStore.cs) checks the active key on each request. |
| `DAY_HOME/tunnel-token`          | Credential to run a named connector                                                                      | Read-only token mount for the optional Compose connector.                                                                                                    |
| `DAY_HOME/backups` and downloads | Unencrypted application data, answers and interaction history                                            | Owner-only server folder. Keep downloaded files out of shared folders and cloud sync.                                                                        |
| PostgreSQL and exports           | Questions and answers, tags, routine definitions, run history, aggregate results and interaction details | Private Docker volumes and host export directory. No TCP database port.                                                                                      |
| Browser                          | Displayed tasks, events, history and application state                                                   | Local host, same-origin policy and browser controls. An extension with page access can read visible content.                                                 |
| Google                           | Tasks, calendar events, invitations and sharing permissions                                              | Google account security and provider controls.                                                                                                               |

**Local secrets, database content and exports are plaintext.** Use full-disk encryption, a private system account, directories with mode `0700` and credential files with mode `0600`. Keep installation folders, downloaded OAuth JSON, database exports and old installation archives out of shared storage, source control and cloud sync. Avoid secrets in interaction details, clipboard history, logs and screenshots.

PostgreSQL uses a private Unix socket with [peer authentication](https://www.postgresql.org/docs/current/auth-peer.html). The [database entry point](../../devops/local/docker/postgres.sh) maps operating system identities to the `dayapp` runtime and `migrator` deployment roles. Keep the [access rules](../../devops/local/docker/pg_hba.conf) and [runtime grants](../../devops/local/docker/permissions.sql) restricted. Treat Docker daemon access as administrative access to all volumes, mounts and processes. See [database export and recovery](../operations/recovery.md).

[Activity comparisons](../frontend/README.md#review-edits-and-deletions) retain changed and deleted values in plaintext, including question answers and task or event details. The app masks some common credential patterns and values over 16,384 characters. Free text can still contain secrets. Reading comparisons requires access to the local interface or storage. The local interface has no login. Keep the computer, database, downloads and safety copies private.

## Settings backups

Only use [Settings backup files](../operations/recovery.md#restore-from-settings) from a trusted source. The file checksum detects accidental damage. Anyone who can edit the file can also recalculate the checksum. An imported answer or activity entry cannot prove its author. Review restored content before allowing assistants to rely on it. A restore can roll back activity history and reintroduce old preferences.

Browser upload, creation and restoration require the local origin and anti-forgery token. The server limits file size and validates types, record references and automation payloads. Backup files live outside the web root. Server-generated IDs select the file and download responses prohibit caching. The [runtime grants](../backend/tools/migration-tool.md#settings-backup-privileges) permit replacement of local records. Keep host and Docker access private.

## MCP clients

Use **Settings → MCP access** to generate, rotate or revoke a key. Grant the [minimum necessary scopes](../integrations/mcp.md#permission-scopes). A planning write scope permits real Google changes, including deletions. A client with activity read permission can see details supplied by other clients. Check the client's storage, approval settings and handling of untrusted task and event text.

The local MCP endpoint is `https://localhost:7443/api/mcp`. A machine client can also use the Bearer key with `GET /api/activity` or `POST /api/activity` on local HTTPS with the corresponding read or write scope. The [Questions API](../business/questions.md#use-the-local-rest-api) also accepts local Bearer requests with `knowledge:read` or `knowledge:write`. The read scope covers the whole collection. Tags never restrict access. Omit browser cookies and Origin for those calls. Key management and Google setup remain browser operations.

The optional [Cloudflare Tunnel](../integrations/cloudflare-tunnel.md) serves only MCP through the Docker connector and one private listener (8081 by default or 8082 for an existing route). With **Path** empty in Cloudflare, the private listener enforces the route restrictions. It accepts only `POST /` and the older `POST /api/mcp` target. Both require the same key and scopes as local MCP. Cloudflare terminates HTTPS and can inspect the Bearer key and message contents. Keep the tunnel disabled unless you trust the service and the account administrators. A healthy connector alone does not validate the public route.

## Respond to exposure

1. If this computer may be compromised, stop the services with `./daybyday down` from the repository root. Disconnect a lost device from the network when possible.
2. For a leaked Google grant, revoke DayByDay from [Google Account connections](https://myaccount.google.com/connections). Replace exposed OAuth credentials in Google Cloud. On a trusted installation, use **Settings → Google** to disconnect and authorize the intended account again.
3. For a leaked MCP key, revoke or rotate it in **Settings → MCP access**. Update every affected client with a replacement key. A tunnel token requires separate [rotation and replica disconnection](https://developers.cloudflare.com/tunnel/reference/tunnel-tokens/).
4. Review saved answers, the interaction history, Google records, sharing settings and local routines. Revoking a credential cannot reverse writes already accepted by Google or recover information a client copied.
