# HTTP and backend

The [host](../../dotnet/DayByDay.Api.Host/Program.cs) serves the local browser and controllers on `https://localhost:7443`. Open the [checked-in OpenAPI contract](openapi.json) or the [local schema](https://localhost:7443/api/openapi/v1.json). Google OAuth authorizes a provider connection. Opening the application requires no identity exchange.

## Response contracts

| Route                                                             | Behaviour                                                                                                                        |
| ----------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------- |
| `GET /api/session`                                                | Local CSRF token and Google connection status. No login is required.                                                             |
| `POST /api/session/google`                                        | Begin authorization with the saved Web client or supplied client ID and secret. Only the localhost callback completes consent.   |
| `DELETE /api/session/google`                                      | Disconnect Google locally.                                                                                                       |
| `GET /api/mcp-access`                                             | Return enabled state, scopes, key identifier and optional public endpoint. Never return the active key.                          |
| `POST /api/mcp-access`                                            | Issue or replace a key using scopes and the expected key identifier. Return the new secret once.                                 |
| `DELETE /api/mcp-access?expectedKeyId=…`                          | Revoke the key after checking its identifier.                                                                                    |
| `/api/questions`, `/api/questions/{id}` and `/api/questions/tags` | [Questions API](../business/questions.md#use-the-local-rest-api) for versioned edits, bounded search, exact tags and tag counts. |
| `GET /api/activity` and `POST /api/activity`                      | Read bounded history and append a linked detail. See [activity API examples](../integrations/mcp.md#activity-history).           |
| `/api/planning/google-tasks` and `/api/planning/calendar`         | List, create, update or delete Google records. Review [limits](../integrations/google-calendar.md).                              |
| `/api/automation`                                                 | Routines, schedule previews, requests, cancellation and run history.                                                             |
| `POST /api/mcp`                                                   | Streamable HTTP with a Bearer token. Discovery and execution have independent scope checks.                                      |

Use the exact local HTTPS authority. The [public MCP URL](../integrations/cloudflare-tunnel.md) is the bare HTTPS hostname. The private Docker listener maps an incoming root POST to the same authenticated MCP handler. For local browser writes, keep the anti-forgery cookie returned by `GET /api/session`, send the matching `X-CSRF` header and supply the local origin. A local program may alternatively send a scoped Bearer header to the activity or questions API without cookies or Origin. No other REST route accepts this credential. Only MCP is accepted through [the connector](../integrations/cloudflare-tunnel.md).

Caller errors use stable codes. On conflict, refresh the record or key state before trying again. After an uncertain remote write check the original record at Google. Keep provider errors, keys and raw requests out of diagnostics. See [conventions](patterns.md) for additions.

## Persistence and installation

[Automation](../../dotnet/DayByDay.Automation.Common.Persistence), [Security](../../dotnet/DayByDay.Security.Common.Persistence) and [Knowledge](../../dotnet/DayByDay.Knowledge.Common.Persistence) own the three EF contexts. The [migration tool](tools/migration-tool.md) runs offline before web startup. [Deployment grants](../../devops/local/docker/permissions.sql) bound what the runtime may change. No PostgreSQL port is published.

Use [the execution guide](../execution-guide.md#debug-the-net-projects) to attach a debugger or export the contract. Run tests against disposable data. See [local verification](../quality/local-verification.md).
