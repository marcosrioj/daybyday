# Architecture decisions

DayByDay is a single-owner desktop browser application served by one .NET process. The [host](../../dotnet/DayByDay.Api.Host/Program.cs) serves the production React bundle, local JSON API, scheduler and MCP transport. There is one local PostgreSQL database. There is no account catalogue, tenant routing or login screen.

## Ownership

| Area       | Authoritative state                                          | Entry points                                                                                                                                                         |
| ---------- | ------------------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Planning   | Google Tasks and the primary Google Calendar                 | [Task and calendar adapters](../../dotnet/DayByDay.Planning.Business.TaskItem/Google), called through the feature services by web and MCP                            |
| Automation | Local schedules and run history                              | [Routines](../../dotnet/DayByDay.Automation.Business.Routine), [scheduler and processing](../../dotnet/DayByDay.Automation.Business.Run)                             |
| Security   | Local interaction history, provider consent and MCP controls | [Activity services](../../dotnet/DayByDay.Security.Business.Session/Activity), [Google connection](../../dotnet/DayByDay.Api.Host/Configuration/GoogleConnection.cs) |
| Deployment | Private installation directory and Compose volumes           | [CLI](../../devops/local/docker/cli.py), [EF runner](../../dotnet/DayByDay.Tools.Migration/Runners/DatabaseMigrationRunner.cs)                                       |

Planning reads and writes directly at Google. Provider identifiers, etags and calendar occurrence boundaries matter. Only routines, runs and interaction history are stored in application tables. A planning operation at Google cannot share a database transaction with the activity record. The [MCP adapter](../../dotnet/DayByDay.Api.Mcp) records an attempt before dispatch and records the outcome separately. Investigate an unfinished operation at Google before retrying it.

## Trust boundaries

The web app trusts local access to the machine. Local HTTPS is bound to IPv4 loopback in [Compose](../../devops/local/docker/compose.yml). The [middleware](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) validates the browser origin and CSRF on changes. Google authorization is optional until planning is needed. The optional connector calls a private listener that accepts only a scoped MCP POST. There is no remote dashboard.

PostgreSQL authenticates separate runtime and migration identities on a Docker socket. The data volume has no network listener. Authorization files and database fields are plaintext. Restrict host and Docker access. See the [threat model](../security/daybyday-threat-model.md), [migration rules](../backend/tools/migration-tool.md), [recovery](../operations/recovery.md) and [reference map](reference-map.md).
