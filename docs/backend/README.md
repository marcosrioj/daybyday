# HTTP and backend

The [host](../../dotnet/DayByDay.Api.Host/Program.cs) serves the local browser and controllers on `https://localhost:7443`. Open the [checked-in OpenAPI contract](openapi.json) or the [local schema](https://localhost:7443/api/openapi/v1.json). Sign in to view the live schema.

## Owner sessions

The ASP.NET Core fallback policy requires authentication for every endpoint, including new routes. Only the entry shell, its assets, minimum session status and the exact entry actions below are public to browsers. Browser writes require an exact HTTPS Origin and the current `X-CSRF` value with its `__Host-Anti` cookie, even for setup and login. Refresh status after sign-in or sign-out. Local and public browser sessions are independent. A missing, revoked or expired session returns a JSON 401. A rejected origin, CSRF check or insufficient scope returns 403. OAuth callbacks return a local redirect with no credentials.

The host serves the [notification worker](../../apps/web/public/notification-worker.js) at `/notification-worker.js` on both browser origins. This static script handles alert clicks and contains no owner data. The [notification list](#mail-notifications) still requires an owner session.

Local scripts can omit cookies and Origin and use a scoped Bearer key for the following operations only. Query strings used for filters and revisions do not expand access.

| Paths                                                                   | Methods and scopes                                                                                                              |
| ----------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------- |
| `/api/questions`, `/api/questions/tags` and either collection's `/{id}` | GET requires `knowledge:read`. POST to create a question and PUT or DELETE on a question or tag UUID require `knowledge:write`. |
| `/api/activity`                                                         | GET requires `activity:read` and POST requires `activity:write`.                                                                |
| `/api/mail/messages`                                                    | POST requires `mail:send`.                                                                                                      |

[MCP](../integrations/mcp.md) uses its own Bearer checks. The [Gmail push handler](../integrations/gmail.md#notification-handling) verifies Pub/Sub credentials and subscription. Neither accepts an owner session as authorization. The [optional browser hostname](../integrations/cloudflare-tunnel.md#enable-browser-access) grants no machine permissions.

## Response contracts

| Route                                                                                         | Behaviour                                                                                                                                                                                                                                                                                  |
| --------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `GET /api/session`                                                                            | Anonymous. Returns CSRF and the entry mode. Only authenticated requests see actual grant status, account and absolute session expiry.                                                                                                                                                      |
| `POST /api/session/setup`                                                                     | First use only. Accepts a proposed Web client ID and secret for required consent. Rejects schedule setup and further attempts after configuration.                                                                                                                                         |
| `POST /api/session/login`                                                                     | Starts identity-only sign-in with the saved client. Supply `{}` or an internal fragment such as `{"returnTo":"/#/questions"}`.                                                                                                                                                             |
| `GET /api/session/google/callback`                                                            | Requires one valid state and its browser binding. A successful first setup or login issues a session. Settings consent returns to Settings.                                                                                                                                                |
| `POST /api/session/logout`                                                                    | Revoke the current owner session and rotate the anti-forgery cookie.                                                                                                                                                                                                                       |
| `POST /api/session/google`                                                                    | Owner only. Begin integration consent with the saved or a replacement client. The initiating origin determines the exact callback.                                                                                                                                                         |
| `DELETE /api/session/google`                                                                  | Disconnect Google locally.                                                                                                                                                                                                                                                                 |
| `GET /api/mcp-access`                                                                         | Return enabled state, scopes, key identifier and optional public endpoint. Never return the active key.                                                                                                                                                                                    |
| `POST /api/mcp-access`                                                                        | Issue or replace a key using scopes and the expected key identifier. Return the new secret once.                                                                                                                                                                                           |
| `DELETE /api/mcp-access?expectedKeyId=…`                                                      | Revoke the key after checking its identifier.                                                                                                                                                                                                                                              |
| `/api/questions`, `/api/questions/{id}`, `/api/questions/tags` and `/api/questions/tags/{id}` | [Questions API](../business/questions.md#use-the-local-rest-api) for versioned edits, bounded search, shared tag changes and linked questions.                                                                                                                                             |
| `GET /api/activity` and `POST /api/activity`                                                  | Read bounded history and append a linked detail. See [activity API examples](../integrations/mcp.md#activity-history).                                                                                                                                                                     |
| `/api/planning/google-tasks` and `/api/planning/calendar`                                     | Read, create, update or delete local tasks and events. The route names keep the Google prefix for compatibility. `GET …/search` and `GET …/changes` filter and page in the database, and `PATCH …/{id}` changes only the fields sent. Review [limits](../integrations/google-calendar.md). |
| `/api/planning/google-tasks/{taskId}/items`                                                   | Checklist items: `GET` lists, `POST` adds one, `PUT` upserts by natural key without changing the checked state, `PATCH` and `DELETE` act on `{itemId}`. A write can send the task etag in `If-Match`.                                                                                      |
| `/api/planning/attachments`                                                                   | `GET ?kind=&ownerId=` lists, `GET {id}` reads the bytes as base64, `POST ?kind=&ownerId=` adds a file of up to 10 MiB and `DELETE {id}` removes it. Kinds are `task`, `event` and `question`.                                                                                              |
| `GET /api/planning/history` and `POST /api/planning/history/undo`                             | List the steps of a record, or undo the latest open operation of a record or by `operation` ID. An undo answers 409 `revision_conflict` when a record changed afterwards.                                                                                                                  |
| `GET /api/planning/sync/status`, `GET …/sync/import-preview`, `POST …/sync/import`            | Counts by sync state, and a [Google import](../integrations/google-calendar.md#import-from-google) with its report. The preview changes nothing.                                                                                                                                           |
| `POST /api/mcp`                                                                               | Streamable HTTP with a Bearer token. Discovery and execution have independent scope checks.                                                                                                                                                                                                |
| `GET /api/mail` and `PUT /api/mail/settings`                                                  | Gmail permission, Pub/Sub names, sorting choice, watch state and the last check. See [Gmail](../integrations/gmail.md).                                                                                                                                                                    |
| `POST /api/mail/watch` and `DELETE /api/mail/watch`                                           | Start or renew, or stop, Gmail notifications.                                                                                                                                                                                                                                              |
| `POST /api/mail/messages`                                                                     | Send one plain-text email with optional attachments and return the Gmail message ID. Accepts a Bearer key with `mail:send` and bodies up to 16 MiB.                                                                                                                                        |
| `POST /api/mail/push`                                                                         | Pub/Sub push through the connector only. Requires a Google-signed token. Answers 503 to ask for redelivery.                                                                                                                                                                                |
| `GET /api/mail/notifications`                                                                 | Owner only. List [mail notifications](#mail-notifications) with read status.                                                                                                                                                                                                               |
| `PUT /api/mail/notifications/read`                                                            | Owner only. Mark selected notifications as read.                                                                                                                                                                                                                                           |
| `GET /api/openai`, `GET /api/openai/models?provider=`                                         | The connection in use, whether it is ready, both connections' state and a connection's model list. See [OpenAI](../integrations/openai.md).                                                                                                                                                |
| `PUT /api/openai/settings`                                                                    | Save `provider`, `model` and `effort`, and use that connection. A Platform model is checked with one short request first.                                                                                                                                                                  |
| `POST /api/openai/chatgpt/connect`, `DELETE /api/openai/chatgpt`                              | Start a ChatGPT sign-in and return the provider URL, or revoke and remove the plan tokens. `false` means revocation was not confirmed.                                                                                                                                                     |
| `PUT /api/openai/platform/key`, `DELETE /api/openai/platform/key`                             | Check a Platform API key with OpenAI and save it, or remove the local copy. The key is never returned.                                                                                                                                                                                     |

The [public MCP URL](../integrations/cloudflare-tunnel.md) is the bare HTTPS hostname. The private Docker listener maps an incoming root POST to the same authenticated MCP handler. The legacy POST path still works.

The [HTTP contract](../../dotnet/DayByDay.Api.Host/Configuration/HttpContract.cs) describes required query and header inputs, selected operation errors and the default JSON error body. The application returns `errorCode`, `messageError` and `data` with a correlation ID. Clients should handle other HTTP failures too, including an empty response from a network intermediary. On conflict, refresh the record or key state before trying again. After an uncertain remote write check the original record at Google. Keep provider errors, keys and raw requests out of diagnostics. See [conventions](patterns.md) for additions.

## Mail notifications

Both routes require an [owner session](#owner-sessions). They read and update local state even when Google is disconnected. No Bearer scope grants access.

`GET /api/mail/notifications` returns a JSON array of up to 100 [confirmed creations](../integrations/gmail.md#notification-handling), newest first. Each entry has an `id` (the Activity UUID), `kind` (`task` or `event`), the [saved title](../security/README.md#what-remains-visible) (`title`), the Google `recordId`, the task `listId` (`null` for events), `createdUtc` and a `read` flag. An empty array means there are no saved notifications.

Send `PUT /api/mail/notifications/read` with the browser's Origin, cookie and `X-CSRF` header. Pass 1–100 notification IDs from the list.

```json
{ "ids": ["1601a89b-b6bb-410f-b296-078bc2835926"] }
```

The response is `200` with `true`. Already read and unknown IDs have no effect. An empty list, more than 100 IDs or an all-zero UUID returns 422 (`invalid_notification_ids`). A missing file gives an empty list. An unreadable or invalid file returns 503 (`mail_unavailable`).

## Read a record and its history

The signed-in browser can fetch one Google record without loading its list or searching a calendar date range. Both reads use the same per-record projection as a list entry. Calendar lists also check the page’s access role. A direct read assumes the owner's primary calendar is writable and applies the per-event checks. Google can still reject a write. They require the owner's Google connection. A machine Bearer token cannot access these routes.

- `GET /api/planning/google-tasks/task42?listId=personal` returns a [Google task](../../dotnet/DayByDay.Models.Planning/Dtos/GoogleTask/GoogleTaskDto.cs). Use the original list ID and a regular task ID. A schedule-only date has no writable task ID.
- `GET /api/planning/calendar/workshop_20261218T180000Z` returns a [primary calendar event](../../dotnet/DayByDay.Models.Planning/Dtos/Calendar/CalendarEventDto.cs). An occurrence has its own ID. A whole series is read-only.

A deleted or missing record returns 404. A disconnected account returns `google_tasks_disconnected` for tasks or `google_reconnect` for events. Local history remains available independently. For example, use either request below with the matching ID.

```http
GET /api/activity?offset=0&limit=10 HTTP/1.1
Host: localhost:7443
DayByDay-Target: list=personal task=task42

GET /api/activity?offset=0&limit=10 HTTP/1.1
Host: localhost:7443
DayByDay-Target: primary event=workshop_20261218T180000Z
```

For [questions and tags](../business/questions.md#use-the-local-rest-api), use the same activity request with `DayByDay-Target: question=66c3be5a-1ea7-4098-b479-a6016502f3f5` or `DayByDay-Target: tag=2c42db54-bc47-4e99-8920-efcdd1db0e89`. Replace the example UUID with the record ID. A question creation links the new ID without copying the answer. Shared renames and deletions record `tag_update` or `tag_delete` and a `question_update` for each linked question.

The [query](../../dotnet/DayByDay.Security.Business.Session/Activity/Queries/GetActivity/GetActivityQueryHandler.cs) matches the target exactly, including case, before pagination. It also includes notes whose original interaction has that target. Source, status and other filters apply to each returned row. The optional header keeps target text out of the activity request URL. Omit it to search all activity. An empty header or one longer than 2,048 characters returns 422.

`GET /api/activity` returns a page, `{"items":[…],"hasMore":false,"total":0}`, not a bare array. `total` counts every row that matches the filters before paging, so `ceil(total / limit)` is the page count. An offset past the end returns no items and the real total. The optional `DayByDay-Search` header (up to 100 characters, ignored when blank, 422 when longer or when it holds control characters) keeps rows whose action, detail, outcome, target or ID contains the text, without regard to case and with `%` and `_` taken literally. It combines with every other filter and, like the target header, keeps typed text out of the URL. The [MCP tool](../integrations/mcp.md#activity-history) retains its existing filters and permissions.

Use concrete list IDs for consistent history. An earlier entry that used the `@default` alias remains associated with that alias. An entry without a usable ID cannot be linked by title. Confirmed browser creations now record the action and target without copying task or event fields. A successful MCP creation retains one interaction. No historical records are rewritten.

## Activity changes

Use `GET /api/activity?changesOnly=true` to filter before pagination. Summaries expose `hasChanges`. An authenticated browser request such as `GET /api/activity?interactionId=20f6b4d7-8cfb-4776-8e20-3a2012076d10` can also return `changes` on the original entry. Each field supplies `field`, `before` and `after`. Null identifies an absent value. [Bearer clients and MCP](../integrations/mcp.md#activity-history) receive summaries and submitted details only.

If a web or REST change commits but its log insert cannot be confirmed, the successful receipt carries `DayByDay-Activity: unconfirmed`. The browser warns the owner. Do not retry a committed edit to replace its history.

## Planning writes

Use the [Google task and event field guide](../integrations/google-calendar.md#use-and-limits) with the [OpenAPI schemas](openapi.json). The [MCP planning tools](../integrations/mcp.md) share the ordinary task and event commands. Read fresh records before writing, preserve their etags and keep the original task list ID. A task's scheduled date and deadline are independent. Recurring calendar edits target an expanded occurrence. The server rejects visibility changes on a recurring occurrence.

For `DELETE /api/planning/calendar/{id}` and `DELETE /api/planning/google-tasks/{id}`, send the original etag in `If-Match`. A task deletion also needs `?listId=personal` with the actual list ID. Missing these inputs returns 400. A revision conflict returns 409. Fetch the current record before another attempt.

Use `GET /api/planning/google-tasks/occurrences?from=2026-12-17&to=2026-12-18` for one scheduled day. The exclusive end date can be up to 62 days after the start. Check `connected` before interpreting the result. [Schedule consent](../integrations/google-calendar.md#check-task-schedules) uses `POST /api/session/google` with `taskOccurrences: true`. Session status includes `occurrencesConfigured` and `occurrencesConnected`.

- `PUT /api/planning/google-tasks/{id}/completion` requires `etag`, `listId`, `dueDate` (explicitly null for an undated task) and `completed`. Take these identifiers from the ordinary task list. An `mcp/` schedule ID cannot be used for a write.
- `PUT /api/planning/calendar/{id}/completion` requires `etag` and `completed`. Use the expanded occurrence ID. A series ID is ineligible. Read [how completion is stored](../integrations/google-calendar.md#complete-one-event).
- Both return the confirmed ID. Pass `false` to reopen one record. On a version or date conflict, reload and verify the specific record again.

The signed-in browser can also send `POST /api/planning/google-tasks/{id}/complete-day` with `{"etag":"v1","listId":"personal","dueDate":"2026-12-18","nextDate":"2026-12-25"}`. Use the original REST ID and version. This action requires an open, editable, top-level repeating task with a scheduled date and no separate deadline. Take the proposed `nextDate` from the linked schedule. The server [checks the native schedule on both dates](../integrations/google-calendar.md#verify-the-next-task-before-completing-this-day), changes only the original status and returns the confirmed original ID. An uncertain PATCH triggers one read of the original record. Never replay the request automatically.

| HTTP result                                                                                             | Meaning                                                                                                                                              |
| ------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------- |
| 409 `google_task_repeat_changed`, 409 `google_task_next_conflict` or 502 `google_task_next_unconfirmed` | The schedule changed, was ambiguous or could not confirm the next occurrence. No completion was sent.                                                |
| 409 `revision_conflict`                                                                                 | The task or revision no longer matches. Refresh before another change.                                                                               |
| 422 `google_task_day_rejected`                                                                          | Google rejected the status change. Missing tasks, denied access, expired consent and rate limits keep their specific errors.                         |
| 409 `google_task_day_open`                                                                              | After an uncertain PATCH, Google returned the same task still open. Review its current state.                                                        |
| 502 `google_task_day_unconfirmed`                                                                       | The PATCH and subsequent read could not establish completion. [Check the original date](../integrations/google-calendar.md#review-a-day-completion). |

The [browser batch runner](../../apps/web/src/shared/lib/batch.ts) sends one request per reviewed record. There is no transaction across provider writes. Inspect the outcome of a partial batch before retrying. Opening a [frontend route](../frontend/README.md#local-routes) can fetch records but cannot submit a change.

## Database backups

The [backup controller](../../dotnet/DayByDay.Operations.Business.Backup/Controllers/BackupController.cs) requires the signed-in owner on either configured HTTPS origin. Writes also require the matching browser origin, anti-forgery cookie and `X-CSRF` header. A Bearer key cannot access any backup operation. See the [recovery workflow](../operations/recovery.md#restore-from-settings) before testing a restore.

| Request                              | Result                                                                                                                                                                                                                                       |
| ------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `GET /api/backups?offset=0&limit=20` | 200 with `items`, `hasMore` and `total`, newest save first. Limit 1–100. `total` counts every stored backup. Each row lists the ID, capture and save times in UTC, size, source, counts for questions, tags and activity, and `hasSettings`. |
| `POST /api/backups`                  | 201 with the new manual backup UUID. No body is required.                                                                                                                                                                                    |
| `GET /api/backups/{id}/download`     | 200 with the validated attachment as `application/octet-stream`. The server supplies a safe download name.                                                                                                                                   |
| `POST /api/backups/upload`           | Send the raw file as `application/octet-stream`, up to 32 MiB. A validated copy returns 201 with its new UUID.                                                                                                                               |
| `POST /api/backups/{id}/restore`     | Send `{"confirmation":"RESTORE"}` for the reviewed UUID. Returns 200 with the safety copy UUID after the replacement commits.                                                                                                                |

Sources are `manual`, `upload` and `safety`. Check `hasSettings` on the selected copy. Version 4 carries planning data and question history. Versions 3 and 4 can include [Mail and OpenAI settings](../operations/recovery.md#settings-in-a-backup). A version 3 safety copy can also contain records alone. Versions 1 and 2 always leave settings unchanged. The [backup feature](../../dotnet/DayByDay.Operations.Business.Backup/Settings/BackupConfiguration.cs) reads and writes settings through the owning feature interfaces.

Missing IDs return 404. A concurrent backup write or full backup directory returns 409. Invalid archives or a wrong confirmation return 422. Oversize backups return 413. A restore briefly excludes other API activity. If the current settings cannot be read, a manual backup fails and a restore with settings can save a records-only safety copy before returning 503. Follow the [recovery steps](../operations/recovery.md#unreadable-settings) and [verify both settings panels after a failed restore](../operations/recovery.md#if-a-restore-fails).

## Persistence and installation

[Security](../../dotnet/DayByDay.Security.Common.Persistence) and [Knowledge](../../dotnet/DayByDay.Knowledge.Common.Persistence) own the two EF contexts. The [migration tool](tools/migration-tool.md) runs offline before web startup. [Deployment grants](../../devops/local/docker/permissions.sql) bound what the runtime may change. No PostgreSQL port is published.

Use [the execution guide](../execution-guide.md#debug-the-net-projects) to attach a debugger or export the contract. Run tests against disposable data. See [local verification](../quality/local-verification.md).
