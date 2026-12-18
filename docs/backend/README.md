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

## Activity changes

Use `GET /api/activity?changesOnly=true` to filter before pagination. Summaries expose `hasChanges`. A local browser request such as `GET /api/activity?interactionId=20f6b4d7-8cfb-4776-8e20-3a2012076d10` can also return `changes` on the original entry. Each field supplies `field`, `before` and `after`. Null identifies an absent value. [Bearer clients and MCP](../integrations/mcp.md#activity-history) receive summaries and submitted details only.

If a web or REST change commits but its log insert cannot be confirmed, the successful receipt carries `DayByDay-Activity: unconfirmed`. The browser warns the owner. Do not retry a committed edit to replace its history.

## Planning writes

Use the [Google task and event field guide](../integrations/google-calendar.md#use-and-limits) with the [OpenAPI schemas](openapi.json). The [MCP planning tools](../integrations/mcp.md) share the ordinary task and event commands. Read fresh records before writing, preserve their etags and keep the original task list ID. A task's scheduled date and deadline are independent. Recurring calendar edits target an expanded occurrence. The server rejects visibility changes on a recurring occurrence.

Use `GET /api/planning/google-tasks/occurrences?from=2026-12-17&to=2026-12-18` for one scheduled day. The exclusive end date can be up to 62 days after the start. Check `connected` before interpreting the result. [Schedule consent](../integrations/google-calendar.md#check-task-schedules) uses `POST /api/session/google` with `taskOccurrences: true`. Session status includes `occurrencesConfigured` and `occurrencesConnected`.

- `PUT /api/planning/google-tasks/{id}/completion` requires `etag`, `listId`, `dueDate` (explicitly null for an undated task) and `completed`. Take these identifiers from the ordinary task list. An `mcp/` schedule ID cannot be used for a write.
- `PUT /api/planning/calendar/{id}/completion` requires `etag` and `completed`. Use the expanded occurrence ID. A series ID is ineligible. Read [how completion is stored](../integrations/google-calendar.md#complete-one-event).
- Both return the confirmed ID. Pass `false` to reopen one record. On a version or date conflict, reload and verify the specific record again.

The local browser can also send `POST /api/planning/google-tasks/{id}/complete-day` with `{"etag":"v1","listId":"personal","dueDate":"2026-12-18","nextDate":"2026-12-25"}`. Use the original REST ID and version. Take the proposed `nextDate` from the linked schedule. The server [checks the native schedule on both dates](../integrations/google-calendar.md#verify-the-next-task-before-completing-this-day), changes only the original status and returns the confirmed original ID. An uncertain PATCH triggers one read of the original record. Never replay the request automatically.

| HTTP result                                                                                             | Meaning                                                                                                                                              |
| ------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------- |
| 409 `google_task_repeat_changed`, 409 `google_task_next_conflict` or 502 `google_task_next_unconfirmed` | The schedule changed, was ambiguous or could not confirm the next occurrence. No completion was sent.                                                |
| 409 `revision_conflict`                                                                                 | The task or revision no longer matches. Refresh before another change.                                                                               |
| 422 `google_task_day_rejected`                                                                          | Google rejected the status change. Missing tasks, denied access, expired consent and rate limits keep their specific errors.                         |
| 409 `google_task_day_open`                                                                              | After an uncertain PATCH, Google returned the same task still open. Review its current state.                                                        |
| 502 `google_task_day_unconfirmed`                                                                       | The PATCH and subsequent read could not establish completion. [Check the original date](../integrations/google-calendar.md#review-a-day-completion). |

The [browser batch runner](../../apps/web/src/shared/lib/batch.ts) sends one request per reviewed record. There is no transaction across provider writes. Inspect the outcome of a partial batch before retrying. Opening a [frontend route](../frontend/README.md#local-routes) can fetch records but cannot submit a change.

## Database backups

The [backup controller](../../dotnet/DayByDay.Operations.Business.Backup/Controllers/BackupController.cs) uses local HTTPS. Writes require the local browser origin, anti-forgery cookie and `X-CSRF` header. A Bearer key cannot access any backup operation. The connector rejects these routes. See the [recovery workflow](../operations/recovery.md#restore-from-settings) before testing a restore.

| Request                              | Result                                                                                                                                                |
| ------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------- |
| `GET /api/backups?offset=0&limit=20` | 200 with `items` and `hasMore`, newest save first. Limit 1–100. Each row lists the ID, capture and save times in UTC, size, source and record counts. |
| `POST /api/backups`                  | 201 with the new manual backup UUID. No body is required.                                                                                             |
| `GET /api/backups/{id}/download`     | 200 with the validated attachment as `application/octet-stream`. The server supplies a safe download name.                                            |
| `POST /api/backups/upload`           | Send the raw file as `application/octet-stream`, up to 32 MiB. A validated copy returns 201 with its new UUID.                                        |
| `POST /api/backups/{id}/restore`     | Send `{"confirmation":"RESTORE"}` for the reviewed UUID. Returns 200 with the safety copy UUID after the replacement commits.                         |

Sources are `manual`, `upload` and `safety`. Missing IDs return 404. A concurrent operation or full backup directory returns 409. Invalid archives or a wrong confirmation return 422. Oversize backups return 413. The UI displays a safe error when the private folder is unavailable. A confirmed restore briefly prevents other API activity.

## Persistence and installation

[Automation](../../dotnet/DayByDay.Automation.Common.Persistence), [Security](../../dotnet/DayByDay.Security.Common.Persistence) and [Knowledge](../../dotnet/DayByDay.Knowledge.Common.Persistence) own the three EF contexts. The [migration tool](tools/migration-tool.md) runs offline before web startup. [Deployment grants](../../devops/local/docker/permissions.sql) bound what the runtime may change. No PostgreSQL port is published.

Use [the execution guide](../execution-guide.md#debug-the-net-projects) to attach a debugger or export the contract. Run tests against disposable data. See [local verification](../quality/local-verification.md).
