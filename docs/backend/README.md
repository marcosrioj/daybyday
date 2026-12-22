# HTTP and backend

The [OpenAPI document](openapi.json) is the exact contract. This guide explains the rules behind it. The [conventions](patterns.md) say how to add an operation.

## Rules for every route

- **Access.** A route needs a browser session unless it is listed as public or for machines. Admin routes need the `admin` role (`admin_only`, 403).
- **Writes from the browser** need the exact origin, the anti-forgery cookie and the `X-CSRF` token from `GET /api/session`.
- **Errors** return `errorCode`, `messageError` and `data` with a correlation ID. Codes are stable, and the web app maps them to text. A code never names a provider's internals.
- **Conflicts** return 409. Tasks and events use an etag (`If-Match` on delete), questions use `version`.
- **Lists** page in the database and return `total`. Instants are UTC and end in `Utc`. Dates without a time are plain dates.
- **Results of a write** are an ID or `true`. Read the record again for its new state.

## Routes

| Route                                                                                      | Purpose                                                                                              |
| ------------------------------------------------------------------------------------------ | ---------------------------------------------------------------------------------------------------- |
| `GET /api/session`                                                                         | Public. The anti-forgery token, the sign-in providers and, when signed in, the person and role       |
| `POST /api/session/login`, `GET /api/session/{provider}/callback`                          | Public. Start sign-in with `{"provider":"google"}`, and the return of every sign-in or consent       |
| `POST /api/session/logout`, `POST /api/account/removal`                                    | End the session, or remove the account                                                               |
| `/api/integrations`                                                                        | List providers with their capabilities, `POST {provider}/connect` and `DELETE {provider}`            |
| `/api/planning/tasks`, `…/task-lists`, `…/calendar`                                        | Tasks with checklists and completion, lists, and events. `search` and `changes` page in the database |
| `/api/planning/history`, `…/attachments`                                                   | The steps of a record, undo, and files up to 10 MiB                                                  |
| `/api/planning/sync`                                                                       | Status, import preview, import, run, conflicts and their resolution                                  |
| `/api/questions`                                                                           | Questions, tags and shared tag changes                                                               |
| `/api/activity`                                                                            | The activity log and notes on an entry                                                               |
| `/api/mail`                                                                                | Sorting settings, watch, notifications and sending                                                   |
| `/api/backups`                                                                             | Create, upload, download and restore                                                                 |
| `/api/mcp-access`, `/api/oauth/requests`, `/api/oauth/connections`, `/api/oauth/audit`     | The person's MCP address, approvals and connected assistants                                         |
| `/api/openai`                                                                              | Whether sorting is ready                                                                             |
| `/api/users`, `/api/admin`                                                                 | Admin only. People, variables, overview and storage                                                  |
| `POST /{user ID}`, `/.well-known/…`, `/api/oauth/register`, `authorize`, `token`, `revoke` | Machines. [MCP and OAuth](../integrations/mcp.md#oauth-reference)                                    |
| `POST /api/mail/push`, `POST /api/planning/sync/notify`                                    | Machines. Signed notifications from a provider, accepted only through the tunnel                     |

## Background work

[SyncWorker](../../dotnet/DayByDay.Api.Host/Sync/SyncWorker.cs) is the only hosted service. Every 30 seconds it runs the sync of each person for whom one is due. A notification only marks a sync or a mailbox window as due and never carries data. Expired history, idempotency keys and OAuth rows are removed by ordinary writes.

## Persistence

[Security](../../dotnet/DayByDay.Security.Common.Persistence), [Knowledge](../../dotnet/DayByDay.Knowledge.Common.Persistence) and [Planning](../../dotnet/DayByDay.Planning.Common.Persistence) each own an EF Core context, a schema and its [migrations](tools/migration-tool.md). Files are in the [object store](object-storage.md). The [grants](../../devops/local/docker/permissions.sql) decide which columns the running app may change.
