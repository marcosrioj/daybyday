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

The REST controller and MCP tools use [the same application interface](../../dotnet/DayByDay.Knowledge.Business.Question/Abstractions/IQuestionService.cs). Both supply the channel of the write. Clients cannot set it in the payload. [Rules](../../dotnet/DayByDay.Knowledge.Business.Question/BusinessRules/QuestionRules.cs) handle normalized tags and unanswered entries. [Question mappings](../../dotnet/DayByDay.Knowledge.Common.Persistence/Configurations/QuestionEntryConfiguration.cs) enforce a concurrency token and index the latest update.

Each [tag](../../dotnet/DayByDay.Knowledge.Common.Persistence/Entities/Tag.cs) has its own UUID and a unique normalized name. A [question–tag link](../../dotnet/DayByDay.Knowledge.Common.Persistence/Configurations/QuestionTagConfiguration.cs) uses the two foreign keys as its primary key and stores the position in that question. Positions are unique within each question. PostgreSQL counts the links grouped by tag. The [API](../business/questions.md#use-the-local-rest-api) and MCP exchange names in the saved order.

[Question writes](../../dotnet/DayByDay.Knowledge.Business.Question/Persistence/QuestionWrites.cs) acquire transaction lock `7443003` before resolving names, checking the revision or removing a link. It serializes writes for the single owner so that simultaneous requests share a newly created tag and cannot race with removal of its last link. Reads remain independent. Deleting a question cascades to its links. A referenced tag cannot be deleted. The application removes only previously linked tags that no question still uses.

The server describes [decision guidance](../integrations/mcp.md#use-answers-to-make-decisions) during MCP initialization. The server enforces scopes, version checks and required write details. The calling assistant decides which evidence applies and when to ask the owner. A revision number identifies the current edit. It cannot reconstruct an earlier answer.

## Trust boundaries

The web app trusts local access to the machine. Local HTTPS is bound to IPv4 loopback in [Compose](../../devops/local/docker/compose.yml). The [middleware](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) validates the browser origin and CSRF on changes. Google authorization is optional until planning is needed. The optional [dedicated hostname](../integrations/cloudflare-tunnel.md#deliver-the-root-to-mcp) uses an empty Path filter. Docker forwards requests to a private listener. [MCP ingress](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) maps the exact root POST on that listener to the authenticated MCP handler before routing. It also accepts `POST /api/mcp` for older clients and checks the original target before dispatch. Local browser navigation never uses this mapping. There is no remote dashboard.

PostgreSQL authenticates separate runtime and migration identities on a Docker socket. The data volume has no network listener. Authorization files and database fields are plaintext. Restrict host and Docker access. See the [threat model](../security/daybyday-threat-model.md), [migration rules](../backend/tools/migration-tool.md), [recovery](../operations/recovery.md) and [reference map](reference-map.md).
