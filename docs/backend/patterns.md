# Backend conventions

The [architecture](../architecture/README.md) explains the decisions. This guide says where code goes and how an operation is built.

## Projects

The [solution](../../DayByDay.slnx) groups projects by module. A project's directory, `.csproj` file, assembly and root namespace share one name: `DayByDay`, the solution folders in order, and the project's own name. Subfolders are appended to the namespace.

| Solution folder               | Contents                                                                                                                                                                                                                                                                                                                                                                          |
| ----------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Api`                         | [Host](../../dotnet/DayByDay.Api.Host/Program.cs): HTTP, sign-in, sync worker and composition. [Mcp](../../dotnet/DayByDay.Api.Mcp): tools that call the feature services.                                                                                                                                                                                                        |
| `<Module>/Business`           | Features: [Question](../../dotnet/DayByDay.Knowledge.Business.Question), [TaskItem](../../dotnet/DayByDay.Planning.Business.TaskItem), [Session](../../dotnet/DayByDay.Security.Business.Session), [Message](../../dotnet/DayByDay.Mail.Business.Message), [OpenAi](../../dotnet/DayByDay.Assistant.Business.OpenAi), [Backup](../../dotnet/DayByDay.Operations.Business.Backup). |
| `<Module>/Common/Persistence` | The EF Core context, entities, configurations and migrations.                                                                                                                                                                                                                                                                                                                     |
| `Security/Common/Domain`      | Rules that every module uses: the current user, roles, limits, variables and capabilities.                                                                                                                                                                                                                                                                                        |
| `Models`                      | Contracts (DTOs), one file each, grouped by module.                                                                                                                                                                                                                                                                                                                               |
| `Common`                      | Errors, telemetry, the shared context base, the [object store](object-storage.md) and the integration tests.                                                                                                                                                                                                                                                                      |
| `Tools`                       | The [migration tool](tools/migration-tool.md) and a [read-only calendar check](../../dotnet/DayByDay.Tools.Integrations) for developers.                                                                                                                                                                                                                                          |

The [architecture tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/ArchitectureTests.cs) enforce this layout.

## Add an operation

1. Put it in the feature that owns the data. A new feature is a new project, registered by its `Add…Business()` method.
2. Define distinct contracts for create, update and read. Use UTC instants with a `Utc` suffix and `DateOnly` for plain dates.
3. Keep the controller thin. The service starts an activity and sends one MediatR request. Keep content and personal data out of traces.
4. Put the request and its handler in `Commands/<Action>` or `Queries/<Action>`. Supporting code goes to `Persistence`, `Projections` or `BusinessRules`, outside those two folders.
5. Throw `ApiErrorException` with a stable code for an error the caller can fix, and map the code to text in the [web client](../../apps/web/src/platform/api.ts). For a value that breaks a rule use `ApiErrorException.Rejected`, which names the field and says what the rule allows, without repeating what the caller sent. Assistants [receive both](../integrations/mcp.md#limits-and-errors).
6. For MCP, call the same service, add the tool to its [scope](../integrations/mcp.md#permissions) and test an allowed and a refused call.
7. Test the rule, the HTTP result and that a second user sees nothing. Then [update the contract](../frontend/README.md#update-the-api-contract).

## Rules

- **Users.** Get the user from `ICurrentUser`. Never compare with a fixed ID and never add behaviour that depends on who the user is. Use `[AdminOnly]` for an administrative route.
- **Providers.** Reach an account through [IAccountProvider, IPlanningProvider or IMailProvider](../integrations/README.md#add-a-provider). Store a provider ID and an external ID, never a name such as Google in a column, route or code.
- **Database.** Use the owning EF Core context. Read with `AsNoTracking`, bounded pages and a stable order. Write once in a transaction with the history entry.
- **Results.** A command returns an ID, a boolean, a text or nothing. The caller reads the new state.
- **Outside calls.** Never assume success after a timeout, and never repeat a send that may have happened.
- **State.** Do not keep state in the process that must survive or be shared. See the [list](../architecture/README.md#state-kept-in-the-process).
- **Settings.** An admin's run-time setting belongs in [Variables](../../dotnet/DayByDay.Security.Common.Domain/Variables.cs). A host setting is an `ENV_` variable documented in [setup](../setup.md#settings-reference).
