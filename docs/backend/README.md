# HTTP and backend

The [OpenAPI document](openapi.json) is the exact contract. This guide explains the rules behind it. The [conventions](patterns.md) say how to add an operation.

## Rules for every route

- **Access.** A route needs a browser session unless it is listed as public or for machines. Admin routes need the `admin` role (`admin_only`, 403).
- **Writes from the browser** need the exact origin, the anti-forgery cookie and the `X-CSRF` token from `GET /api/session`.
- **Errors** return `errorCode`, `messageError` and `data` with a correlation ID. Codes are stable, and the web app maps them to text. A code never names a provider's internals.
- **Conflicts** return 409. Tasks and events use an etag (`If-Match` on delete), questions use `version`.
- **Lists** page in the database and return `total`. Instants are UTC and end in `Utc`. Dates without a time are plain dates.
- **Results of a write** are an ID, an etag or `true`. A batch, an undo and a sync say what they did. Read the record again for its new state.
- **Undo.** A write to a task, an event or a question names its operation in the response header `DayByDay-Operation`. Undoing that operation takes back everything the write changed, such as the next date that a completed repeating task opened. In the history of a record, `records` counts what an operation changed.
- **Batches** take 1 to 100 items and run them in order. Each item succeeds or fails alone and has its result in the same place. The whole batch is one operation.
- **Size.** A request holds up to 64 KiB, a record with a long text or a batch 2 MiB, a file or a message with files 16 MiB, and a backup 32 MiB. A larger one returns `request_too_large` (413).

### One source, one record

A create of a task, an event or a question that is already there returns the ID of that record and changes nothing. The response then has the header `DayByDay-Existing: true`, and `existing` marks the item in the result of a batch. The rule is in the feature and in the database, so it is the same for the web app, mail sorting and MCP.

| What the request comes from  | Its source                                                                                                              |
| ---------------------------- | ----------------------------------------------------------------------------------------------------------------------- |
| An email                     | `provider` and `externalId`, such as `gmail` and the `Message-ID` without its angle brackets                            |
| An event of another calendar | `provider` and `externalId`, such as `outlook-calendar` and the ID of the event there                                   |
| Any other task or event      | The title, without case, accents or repeated spaces, with the start of an event or the dates, list and parent of a task |
| A question                   | Its current words, without case, accents or repeated spaces                                                             |

- A named source finds its record also after it was completed, renamed or moved. A request without one compares the current title and dates, and a completed task never blocks a new one.
- A deleted record never blocks a new one.
- Two requests at the same moment make one record. The unique index on the user, provider and external ID refuses the second task or event, which then returns the first. The question writes of one person wait for each other.
- A source is saved in the `provider` and `external_id` columns until a connected provider holds a copy. They then name that copy, and `external_etag` is set. The record keeps an ID made from its source, so it is still found.

## Routes

| Route                                                                                      | Purpose                                                                                                                                                                                                                        |
| ------------------------------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `GET /api/session`                                                                         | Public. The anti-forgery token, the sign-in providers and, when signed in, the person and role                                                                                                                                 |
| `POST /api/session/login`, `GET /api/session/{provider}/callback`                          | Public. Start sign-in with `{"provider":"google"}`, and the return of every sign-in or consent                                                                                                                                 |
| `POST /api/session/logout`, `POST /api/account/removal`                                    | End the session, or remove the account                                                                                                                                                                                         |
| `/api/integrations`                                                                        | List providers with their capabilities, `POST {provider}/connect` and `DELETE {provider}`                                                                                                                                      |
| `/api/planning/tasks`, `…/task-lists`, `…/calendar`                                        | Tasks with checklists and completion, lists, and events. `search` and `changes` page in the database                                                                                                                           |
| `…/tasks/batch`, `…/tasks/batch/delete`, `…/calendar/batch/delete`                         | Several records at once: create (`POST`) and edit (`PATCH`) tasks, and delete tasks or events                                                                                                                                  |
| `/api/planning/history`, `…/attachments`                                                   | The steps of a record, undo, and files up to 10 MiB                                                                                                                                                                            |
| `/api/planning/records`                                                                    | The present titles and times of up to 1,000 tasks and events at once, by their IDs                                                                                                                                             |
| `/api/planning/sync`                                                                       | Status, import preview, import, run, conflicts and their resolution                                                                                                                                                            |
| `/api/questions`                                                                           | Questions, tags and shared tag changes. `PATCH` edits a part, and `batch` creates or edits several                                                                                                                             |
| `/api/overview`                                                                            | `today`, `search` and `changes` across tasks, events and questions. They leave mail out                                                                                                                                        |
| `/api/activity`                                                                            | The activity log and notes on an entry                                                                                                                                                                                         |
| `/api/mail`                                                                                | Sorting settings, watch, notifications and sending. Only [MCP](../integrations/mcp.md) reads mail                                                                                                                              |
| `/api/sms`                                                                                 | [Text messages](../integrations/sms.md): the phone and its choices, people with what allows a message to them, reminders, conversations with their tasks and events, drafts and sending. `simulation` works only in simulation |
| `/api/backups`                                                                             | Create, upload, download and restore                                                                                                                                                                                           |
| `/api/mcp-access`, `/api/oauth/requests`, `/api/oauth/connections`, `/api/oauth/audit`     | The person's MCP address, approvals and connected assistants                                                                                                                                                                   |
| `/api/mcp-access/settings`, `/api/oauth/connections/{id}/central-memory`                   | The rules for assistants with the days until a no is asked again, and the answer of one connection                                                                                                                             |
| `/api/encryption`                                                                          | The state of the person's [key](../security/encryption.md). `POST key` creates or changes it                                                                                                                                   |
| `/api/openai`                                                                              | Whether email sorting and the reading of text messages are ready, with the model and level of each                                                                                                                             |
| `/api/users`, `/api/admin`                                                                 | Admin only. People, variables, overview, storage and, under `sms`, the service numbers                                                                                                                                         |
| `POST /{user ID}`, `/.well-known/…`, `/api/oauth/register`, `authorize`, `token`, `revoke` | Machines. [MCP and OAuth](../integrations/mcp.md#oauth-reference)                                                                                                                                                              |
| `POST /api/mail/push`, `POST /api/planning/sync/notify`                                    | Machines. Signed notifications from a provider, accepted only through the tunnel                                                                                                                                               |
| `POST /api/sms/inbound`, `POST /api/sms/status/{reference}`                                | Machines. Signed forms from the provider of text messages, up to 32 KiB, accepted only through the tunnel at exactly these addresses                                                                                           |

## Background work

Two hosted services decide when something runs. [SyncWorker](../../dotnet/DayByDay.Api.Host/Sync/SyncWorker.cs) runs the sync of each person for whom one is due, every 30 seconds. [SmsWorker](../../dotnet/DayByDay.Api.Host/Sync/SmsWorker.cs) runs the text messages that are due every 5 seconds: what arrived, reminders, what waits to be sent and states to look up. Once a minute it also looks after the numbers, the costs and what is old. A notification only marks a sync or a mailbox window as due and never carries data. Expired history, idempotency keys and OAuth rows are removed by ordinary writes.

## Persistence

[Security](../../dotnet/DayByDay.Security.Common.Persistence), [Knowledge](../../dotnet/DayByDay.Knowledge.Common.Persistence), [Planning](../../dotnet/DayByDay.Planning.Common.Persistence) and [Sms](../../dotnet/DayByDay.Sms.Common.Persistence) each own an EF Core context, a schema and its [migrations](tools/migration-tool.md). Files are in the [object store](object-storage.md). The [grants](../../devops/local/docker/permissions.sql) decide which columns the running app may change. Questions, answers, activity texts and text messages are stored [encrypted](../security/encryption.md), so SQL cannot search them.
