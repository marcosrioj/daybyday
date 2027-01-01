# Architecture

DayByDay is one ASP.NET Core application with a React web app, a PostgreSQL database and an S3-compatible object store. It serves many people, and each one works in a private workspace.

```text
browser ──┐                    ┌── PostgreSQL (security, memory, planning, messages)
assistant ├── DayByDay.Api.Host ┼── object store (attachments, backups, waiting files)
provider ─┘   web · API · MCP   ├── providers (Google): sign-in, sync, email
              sync and message  ├── OpenAI: understanding messages
              workers           └── Twilio: text messages, when an admin turns them on
```

## Decisions

- **Everyone is equal, and admin is a role.** No account is special to the configuration, the data or the code. Administrative resources need the `admin` role, and any number of people can hold it.
- **Every behaviour is a command or a query.** Its handler holds [the whole flow](../backend/patterns.md#where-logic-lives). The web app, MCP, sync and the worker of messages only send requests, so no rule is written twice or known to one of them alone.
- **The database is the source of truth.** Tasks, events, questions and activity are saved here first and work without any integration.
- **Integrations stand beside the features.** The [sync engine](../integrations/README.md#two-way-sync) copies between the database and a provider. Every linked record stores a provider ID, an external ID and an external etag, never a Google field. Without an etag the first two say [where the record came from](../backend/README.md#one-source-one-record).
- **Sign-in and integrations are separate.** An identity (`security.user_identities`) says who a person is at one provider. An integration (`security.integrations`) holds the access they gave. Both go through [IAccountProvider](../../dotnet/DayByDay.Security.Business.Session/Integrations/Abstractions/IAccountProvider.cs).
- **Every row carries its user.** One database and one schema set serve everyone, with a `user_id` column and a query filter. There is no tenant catalogue and no database for each person.
- **Questions and answers are encrypted for each person.** The app encrypts them, their history and the activity texts with [a key for each person](../security/encryption.md), which the database holds only encrypted. The app and not the browser opens them, because search and assistants need the text on the server.
- **The application keeps no file.** Records are rows, files are objects, host settings are environment variables and run-time settings are [variables](../operations/admin.md#variables) in the database. The container has no volume, so it can be replaced or copied.
- **One key understands email and texts.** OpenAI is a service of the installation. It only answers a question that a handler asks, for people who turned it on, and the handler checks the answer. Everything else about AI belongs to the person's own assistant, over MCP.
- **Email and texts are one kind of thing.** SMS and email are channels of [Messages](../integrations/messages.md), and Twilio and Gmail are providers. One feature owns the conversation, what a message means and what comes of it. A channel adds what only it has, such as recipients or consent, and a provider only authenticates, translates and carries. So a new provider gets every rule and every use of OpenAI without code for it.
- **Two copies, one owner each.** The mailbox decides what is in it, and the database what DayByDay did with a message. New email is saved here only after the person agreed to it, and that agreement lets OpenAI read nothing.
- **A message does nothing by itself.** What it would add is offered or added as the person chose, and what it would change is only suggested. [What to send](../integrations/messages.md#how-a-message-travels) is an order in the database, and everything is checked again before the one request to the provider. An uncertain answer is looked up and never sent again.
- **The memory is questions and answers.** What assistants remember, their [central memory](../integrations/mcp.md#central-memory), is the person's questions, answers and tags, on the page **Memory**. There is no other table or search for it. The module, its schema and its permissions are called Memory too.

## Who owns what

| Module     | Owns                                                                                                                                                                                                                                                                                | Schema     |
| ---------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------- |
| Security   | People, identities, integrations, sessions, OAuth, activity, variables and private documents                                                                                                                                                                                        | `security` |
| Memory     | The memory: questions, answers, tags and their history                                                                                                                                                                                                                              | `memory`   |
| Planning   | Lists, tasks, checklists, events, attachments, history and the sync state                                                                                                                                                                                                           | `planning` |
| Messages   | Conversations and messages of every channel with what came of them, the people in them, drafts, reminders by message, choices for OpenAI, mailboxes and their position, phones, consents, service numbers and costs. It reads, adds, changes and completes records through Planning | `messages` |
| Assistant  | The request to OpenAI. It keeps nothing                                                                                                                                                                                                                                             | none       |
| Operations | Backups, through the contexts of the other modules                                                                                                                                                                                                                                  | none       |

- A write and its history entry share one transaction. An operation, including a batch, is undone as a whole. History is kept for 180 days.
- Concurrency uses an etag on planning records and a version on questions. A stale write answers 409.
- Activity records are written before and after an MCP call, apart from the change itself, so an interrupted call is still visible. The service that makes a change names the record, and each record it touches gets an entry. The end of the call and those entries share one transaction. The activity of a task is found by the ID of the task, because its list can change.

## State kept in the process

DayByDay runs as one process today. Everything durable is already in PostgreSQL or the object store. What follows lives in memory. It is the full list of what a release with several servers has to move or coordinate, and nothing of that release is built yet.

| State                                                                                                                                                         | If the process restarts                                          | With several servers                                    |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------- | ------------------------------------------------------- |
| Browser sessions ([BrowserAuthentication](../../dotnet/DayByDay.Api.Host/Configuration/BrowserAuthentication.cs))                                             | People sign in again                                             | Move to the database or a shared cache                  |
| Open sign-ins and consents ([ConsentAttempts](../../dotnet/DayByDay.Security.Business.Session/Integrations/ConsentAttempts.cs))                               | The person starts again                                          | Move with the sessions                                  |
| One sync run for each person ([SyncRuns](../../dotnet/DayByDay.Planning.Business.TaskItem/Sync/SyncRuns.cs))                                                  | The next tick runs again                                         | Use a database lock for each person                     |
| The sync timer ([SyncWorker](../../dotnet/DayByDay.Api.Host/Sync/SyncWorker.cs))                                                                              | Starts again                                                     | Run it on one server, or share the people among servers |
| The timer of messages ([MessageWorker](../../dotnet/DayByDay.Api.Host/Sync/MessageWorker.cs))                                                                 | Starts again. What is due and who works on it is in the database | Safe on each server                                     |
| Pausing a person for a restore, removal or new key ([BackupGate](../../dotnet/DayByDay.Operations.Business.Backup/Persistence/BackupGate.cs), BackupFiles)    | The change rolls back                                            | Use a database lock for each person                     |
| Rate limits ([OAuthRateLimits](../../dotnet/DayByDay.Api.Host/Configuration/OAuthRateLimits.cs) and the host's limiter)                                       | Counters start at zero                                           | Count in a shared cache or at the edge                  |
| Copies: access tokens ([ProviderTokens](../../dotnet/DayByDay.Security.Business.Session/Integrations/ProviderTokens.cs)), variables (5 seconds), signing keys | Read again                                                       | Safe on each server                                     |

For a message that changes the planner, [OperationContext](../../dotnet/DayByDay.Planning.Business.TaskItem/Persistence/OperationContext.cs) carries the processing details only during that write. It restores the previous fields when the call ends, including on failure. A restart drops the in-progress context. Saved activity entries and pending proposals keep their own encrypted copies. The browser holds a reprocessing report only while its dialog is open.

Question and planning writes and messages already use PostgreSQL locks. New work should do the same instead of adding to this table.
