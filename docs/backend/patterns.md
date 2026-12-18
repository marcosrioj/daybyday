# Querify backend patterns in DayByDay

Start with the [agent instructions](../../AGENTS.md) and the [execution guide](../execution-guide.md). The [reference map](../architecture/reference-map.md) lists the Querify examples and documents behind these conventions. The [architecture decision](../architecture/README.md) explains why each installation has one owner, one web process and one PostgreSQL database.

## Find the owning project

The [solution](../../DayByDay.slnx) groups projects by module and responsibility. Start each project name with `DayByDay`, follow the solution folders in order and append at most one project name segment. The directory under `dotnet/` or `tests/`, the `.csproj` filename without its extension, the assembly and the root namespace must match. Append source subfolders to the root namespace in the same order. Keep interface labels out of .NET folder and project names. Group web features directly under each module’s `Business` folder.

For example, `Planning/Business` contains [DayByDay.Planning.Business.TaskItem.csproj](../../dotnet/DayByDay.Planning.Business.TaskItem/DayByDay.Planning.Business.TaskItem.csproj). The [host](../../dotnet/DayByDay.Api.Host/Program.cs) in `Api` configures the server and the HTTP and MCP adapters. The [composition root](../../dotnet/DayByDay.Api.Host/Extensions/ServiceCollectionExtensions.cs) registers each feature through its `Add*Business()` method and adds the feature assemblies to MVC for controller discovery.

The `Api` folder also contains [DayByDay.Api.Mcp](../../dotnet/DayByDay.Api.Mcp). Its tools and resources call the Planning, Knowledge, Security and Automation service interfaces. Keep validation, concurrency and persistence in the owning features. For a new MCP operation, define the required [scope and tool contract](../integrations/mcp.md#permission-scopes), enforce it on the server and test both authorized and denied requests.

| Solution folder       | Feature projects                                                                                                                    | Responsibilities                                                                                    |
| --------------------- | ----------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------- |
| `Operations/Business` | [Backup](../../dotnet/DayByDay.Operations.Business.Backup)                                                                          | Coordinate local snapshots, file validation and recovery through the three owning EF Core contexts. |
| `Knowledge/Business`  | [Question](../../dotnet/DayByDay.Knowledge.Business.Question)                                                                       | Validate questions and answers, normalize tags, search, count and reconcile versions.               |
| `Planning/Business`   | [TaskItem](../../dotnet/DayByDay.Planning.Business.TaskItem)                                                                        | Validate and apply Google Tasks and Calendar operations.                                            |
| `Automation/Business` | [Routine](../../dotnet/DayByDay.Automation.Business.Routine) and [Run](../../dotnet/DayByDay.Automation.Business.Run)               | Preview schedules, process requests and read run history.                                           |
| `Security/Business`   | [Session](../../dotnet/DayByDay.Security.Business.Session) and [activity](../../dotnet/DayByDay.Security.Business.Session/Activity) | Manage Google consent, local CSRF state, MCP keys and interaction history.                          |

Within a module, `Common/Domain` holds shared rules and `Common/Persistence` owns the EF Core context, entities, configurations, migrations and model snapshot. [Common/EntityFramework/Core](../../dotnet/DayByDay.Common.EntityFramework.Core) holds the shared context base and PostgreSQL function mappings. The top-level `Models` folder groups contracts by module. `Common/Infrastructure` contains shared error handling and telemetry. [DayByDay.Common.Infrastructure.Test.IntegrationTest](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest) lives in `Common/Infrastructure/Test/IntegrationTest` and [DayByDay.Tools.Test.Integrations](../../tests/DayByDay.Tools.Test.Integrations) lives in `Tools/Test`. `Solution Items` exposes shared build files, Docker configuration and documentation.

[Migration](../../dotnet/DayByDay.Tools.Migration) manages offline schema updates. [Provider integrations](../../dotnet/DayByDay.Tools.Integrations) run separately from the web host.

## Add an operation

1. Identify the feature that owns the behaviour. For a new feature, create a physical project and place it in the appropriate solution folder. Reference it directly from the [host](../../dotnet/DayByDay.Api.Host/DayByDay.Api.Host.csproj) and [tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/DayByDay.Common.Infrastructure.Test.IntegrationTest.csproj). Register services and handlers in `Extensions/ServiceCollectionExtensions.cs`. Keep versions in [Directory.Packages.props](../../Directory.Packages.props) and update the affected lockfiles.
2. Define each contract in its own file under `DayByDay.Models.<Module>/Dtos/<Feature>`. Give create, update and read operations distinct DTOs. Each write request declares its fields directly without inheritance. Persist and return instants in UTC with a `Utc` suffix. Use `DateOnly` for dates without a time. The frontend formats instants for the selected time zone.
3. Map the route and HTTP result in `Controllers`. Inject the interface from `Abstractions`. In `Service`, start an activity with a constant name and dispatch a single MediatR request, propagating the cancellation token. [Feature telemetry](../../dotnet/DayByDay.Common.Infrastructure.Telemetry/FeatureTelemetry.cs) uses the `DayByDay.Business` source. Keep content, personal identifiers and credentials out of spans.
4. Keep each request and handler together in `Commands/<Action>` or `Queries/<Action>`. For example, [GetActivity](../../dotnet/DayByDay.Security.Business.Session/Activity/Queries/GetActivity) contains the bounded activity query and its handler. Follow the [CQRS folder conventions](#cqrs-folders) for supporting code.
5. For a client-correctable error, throw `ApiErrorException` with a stable code. The [middleware](../../dotnet/DayByDay.Api.Host/Middleware/ApiErrorHandlingMiddleware.cs) adds the request correlation ID. Map known codes to English messages in the [web client](../../apps/web/src/platform/api.ts) and avoid displaying server diagnostics. See the [HTTP reference](README.md#response-contracts) for response codes.
6. Add cases in `Tests/<Feature>` and cover observable behaviour in the [HTTP checks](../../tests/http_checks.py). For contract changes, export the server's OpenAPI document and [regenerate the frontend types](../frontend/README.md#update-the-api-contract). Update the owning guide with a synthetic example and the tests that verify it.

## CQRS folders

The [architecture tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/ArchitectureTests.cs) reserve `Commands` and `Queries` for registered MediatR requests and their handlers. Keep supporting files outside both trees, within the feature that owns the behaviour.

- [Persistence](../../dotnet/DayByDay.Knowledge.Business.Question/Persistence) coordinates question writes and updates tag links.
- [Projections](../../dotnet/DayByDay.Knowledge.Business.Question/Projections) maps stored questions to the read contract.
- [BusinessRules](../../dotnet/DayByDay.Knowledge.Business.Question/BusinessRules) validates input and search filters. Put pure rules shared across features in `Common.Domain/BusinessRules/<Feature>`.
- [Evaluation](../../dotnet/DayByDay.Automation.Business.Run/Evaluation/RunEvaluation.cs) calculates the summary for each routine.

## Writes, reads and persistence

A command returns `Guid`, `bool`, `string` or no value. A Google create returns an external string ID. A routine create returns a UUID. Request updated state separately. Preserve provider etags, stable operation IDs, UTC timestamps and date-only task deadlines. Do not infer local success when Google times out.

Use an owning EF context for every .NET database operation. Project only the requested fields with `AsNoTracking`, bounded pages and deterministic ordering. [Activity reads](../../dotnet/DayByDay.Security.Business.Session/Activity/Queries/GetActivity/GetActivityQueryHandler.cs) use timestamp and UUID order. The server opens and closes each interaction independently of the remote call. Append follow-up details without rewriting the caller's original account.

## Change a schema

Use the [migration guide](tools/migration-tool.md). Keep released migrations immutable. The installer upgrades all three active schemas under the migration identity before starting the web app. Review role privileges for every table and field, rehearse installation and restore, and keep version compatibility explicit.

## Local processing

The [scheduler](../../dotnet/DayByDay.Automation.Business.Run/HostedServices/RunScheduler.cs) creates a scope. The [processor](../../dotnet/DayByDay.Automation.Business.Run/Service/RunProcessorService.cs) dispatches one [request](../../dotnet/DayByDay.Automation.Business.Run/Commands/ProcessDueRuns) to handle due work. Preserve cancellation and time limits. Keep provider writes out of the scheduler and avoid putting raw task text in telemetry.
