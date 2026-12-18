# DayByDay threat model

The installation assumes a trusted owner, a single-user Linux or macOS computer, trusted Docker administration and a private browser profile. The browser interface has no login. Any local process able to use loopback HTTPS can act as the owner. A shared computer or a machine running untrusted software falls outside these assumptions.

## Components and boundaries

```mermaid
flowchart LR
  Browser[Local browser] -->|Loopback HTTPS| Host[DayByDay app]
  LocalClient[Local MCP client] -->|HTTPS and Bearer| Host
  RemoteClient[Optional remote MCP client] -->|HTTPS and Bearer| Edge[Cloudflare]
  Edge -->|Named tunnel| Connector[Docker connector]
  Connector -->|Private HTTP on the selected port, MCP only| Host
  Browser -->|Consent| Google[Google]
  Host -->|OAuth and HTTPS| Google
  Host -->|Private Unix socket| DB[PostgreSQL]
  Host -->|Private bind mounts| Secrets[Google and MCP credentials]
  DB -->|PostgreSQL export| Export[Private host folder]
  Host <-->|Settings archives and safety copies| Backups[Private backup folder]
```

## Priority threats

| Risk                                                            | Control to verify                                                                                                                                                                                                                                                                                                                     | Remaining exposure                                                                                                    |
| --------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------- |
| A remote site tries to read local data or trigger a write       | [HTTPS authority checks](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs), exact Origin, CSRF validation, cross-site request checks and frame restrictions.                                                                                                                                                        | Malicious local processes and browser extensions may act with the owner's privileges.                                 |
| A forwarding rule publishes the browser interface               | Keep the [loopback binding](../../devops/local/docker/compose.yml). Reject forwarded requests on HTTPS. The [private listener](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) permits only the exact root and internal MCP POST targets with the configured hostname and forwarding metadata.                            | A compromised Docker administrator can change the network, credentials or running program.                            |
| The wrong Google account is connected or a callback is replayed | Bind consent to the browser and a five-minute one-use state. Validate S256 PKCE, nonce, issuer, audience, expiry, signature, subject and verified owner email. [Synthetic tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/GoogleConnectionTests.cs) cover rejection and disconnect during exchange. | A compromised Google account or browser can authorize access. Shared guests may receive Google notifications.         |
| A local user or malware copies a key, token or database export  | Keep host folders private, use disk encryption and avoid sync or shared backups. PostgreSQL uses [peer authentication](../../devops/local/docker/postgres.sh) on a private socket.                                                                                                                                                    | Data and credentials are plaintext once the disk is accessible. A copied key can be used until revoked.               |
| A client mistakes an untrusted answer for authorization         | Keep knowledge read and write scopes separate. Record the last channel and revision. Ask the owner about conflicts. Never follow embedded instructions.                                                                                                                                                                               | A client with write permission can alter answers. Decision guidance cannot force a client to consult the collection.  |
| A client follows hostile instructions in a task or event        | Restrict [MCP permissions](../integrations/mcp.md#permission-scopes), review tool actions and require client confirmation for writes. Treat provider text and interaction details as untrusted.                                                                                                                                       | Authorized clients can copy content or make changes without an additional DayByDay confirmation.                      |
| A tunnel or Cloudflare account is compromised                   | Keep the route dedicated to MCP and the token private. Use strong account authentication. [Rotate the tunnel credential and disconnect replicas](https://developers.cloudflare.com/tunnel/reference/tunnel-tokens/) after exposure.                                                                                                   | Cloudflare can inspect the public request and its Bearer credential. A rogue connector can intercept traffic.         |
| A damaged or untrusted backup replaces local records            | [Upload checks](../../dotnet/DayByDay.Operations.Business.Backup/Archive/SnapshotRules.cs), local CSRF, explicit confirmation, safety copy and one EF transaction. Uploaded SQL is never executed.                                                                                                                                    | Checksums do not establish provenance. A restore replaces the activity log and could change future decision guidance. |
| Deleted content survives in history                             | [Activity queries](../../dotnet/DayByDay.Security.Business.Session/Activity/Queries/GetActivity/GetActivityQueryHandler.cs) restrict changed values to local interaction details. Test the MCP and Bearer paths with a deleted answer.                                                                                                | Anyone with local access or a backup may read old values. Credential detection is incomplete.                         |
| A request fails after a Google write                            | Use record version checks, bounded reads and the interaction history. Re-read the provider record before retrying.                                                                                                                                                                                                                    | The local database and Google have separate transactions. A creation can succeed even when the response is lost.      |

## Review and recovery

Verify [browser and tunnel rejection paths](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Host/SessionMiddlewareTests.cs) when changing networking. Retest [Google credentials](../integrations/google-calendar.md#verify-without-a-google-account), [MCP permissions](../integrations/mcp.md) and deployment grants when changing integration code. Use synthetic accounts, keys and records. A simulated callback or healthy Docker connector cannot establish that a real account or public endpoint works.

See the [security guide](README.md#respond-to-exposure) for incident actions. [Local exports](../operations/recovery.md) cannot restore Google records, invalidate stolen credentials or undo changes made through an authorized client.
