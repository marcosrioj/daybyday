# Architecture decisions

DayByDay is a single-owner desktop browser application served by one .NET process. The [host](../../dotnet/DayByDay.Api.Host/Program.cs) serves the production React bundle, local JSON API, scheduler and MCP transport. There is one local PostgreSQL database. There is no account catalogue, tenant routing or login screen.

## Ownership

| Area       | Authoritative state                                          | Entry points                                                                                                                                                              |
| ---------- | ------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Knowledge  | Local questions, answers and normalized tags                 | [Question feature](../../dotnet/DayByDay.Knowledge.Business.Question) called by the local REST controller and [MCP tools](../../dotnet/DayByDay.Api.Mcp/QuestionTools.cs) |
| Planning   | Google Tasks and the primary Google Calendar                 | [Task and calendar adapters](../../dotnet/DayByDay.Planning.Business.TaskItem/Google), called through the feature services by web and MCP                                 |
| Automation | Local schedules and run history                              | [Routines](../../dotnet/DayByDay.Automation.Business.Routine), [scheduler and processing](../../dotnet/DayByDay.Automation.Business.Run)                                  |
| Security   | Local interaction history, provider consent and MCP controls | [Activity services](../../dotnet/DayByDay.Security.Business.Session/Activity), [Google connection](../../dotnet/DayByDay.Api.Host/Configuration/GoogleConnection.cs)      |
| Deployment | Private installation directory and Compose volumes           | [CLI](../../devops/local/docker/cli.py), [EF runner](../../dotnet/DayByDay.Tools.Migration/Runners/DatabaseMigrationRunner.cs)                                            |

Planning reads and writes directly at Google. Provider identifiers, etags and calendar occurrence boundaries matter. Questions are independent of Google records and the activity log. A planning operation at Google cannot share a database transaction with the activity record. The [MCP adapter](../../dotnet/DayByDay.Api.Mcp) records an attempt before dispatch and records the outcome separately. Investigate an unfinished operation at Google before retrying it.

## Knowledge and decisions

The REST controller and MCP tools use [the same application interface](../../dotnet/DayByDay.Knowledge.Business.Question/Abstractions/IQuestionService.cs). Both supply the channel of the write. Clients cannot set it in the payload. [Rules](../../dotnet/DayByDay.Knowledge.Business.Question/BusinessRules/QuestionRules.cs) handle normalized tags and unanswered entries. [EF mappings](../../dotnet/DayByDay.Knowledge.Common.Persistence/Configurations/QuestionEntryConfiguration.cs) enforce a concurrency token and index the latest update and tag membership. Storing the small tag set on the entry lets an edit replace the answer and all tag associations in one write. Counts group distinct per-entry labels in PostgreSQL.

The server describes [decision guidance](../integrations/mcp.md#use-answers-to-make-decisions) during MCP initialization. The server enforces scopes, version checks and required write details. The calling assistant decides which evidence applies and when to ask the owner. A revision number identifies the current edit. It cannot reconstruct an earlier answer.

## Trust boundaries

The web app trusts local access to the machine. Local HTTPS is bound to IPv4 loopback in [Compose](../../devops/local/docker/compose.yml). The [middleware](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) validates the browser origin and CSRF on changes. Google authorization is optional until planning is needed. The optional connector calls a private listener that accepts only a scoped MCP POST. There is no remote dashboard.

PostgreSQL authenticates separate runtime and migration identities on a Docker socket. The data volume has no network listener. Authorization files and database fields are plaintext. Restrict host and Docker access. See the [threat model](../security/daybyday-threat-model.md), [migration rules](../backend/tools/migration-tool.md), [recovery](../operations/recovery.md) and [reference map](reference-map.md).
