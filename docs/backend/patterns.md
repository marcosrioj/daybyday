# Backend conventions

The [architecture](../architecture/README.md) explains the decisions. This guide says where code goes and how an operation is built.

## Projects

The [solution](../../DayByDay.slnx) groups projects by module. A project's directory, `.csproj` file, assembly and root namespace share one name: `DayByDay`, the solution folders in order, and the project's own name. Subfolders are appended to the namespace.

| Solution folder               | Contents                                                                                                                                                                                                                                                                                                                                                                                                         |
| ----------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Api`                         | [Host](../../dotnet/DayByDay.Api.Host/Program.cs): HTTP, sign-in, the workers and composition. [Mcp](../../dotnet/DayByDay.Api.Mcp): tools that call the feature services.                                                                                                                                                                                                                                       |
| `<Module>/Business`           | Features: [Question](../../dotnet/DayByDay.Memory.Business.Question), [TaskItem](../../dotnet/DayByDay.Planning.Business.TaskItem), [Session](../../dotnet/DayByDay.Security.Business.Session), [Conversation](../../dotnet/DayByDay.Messages.Business.Conversation) for email and texts, [OpenAi](../../dotnet/DayByDay.Assistant.Business.OpenAi), [Backup](../../dotnet/DayByDay.Operations.Business.Backup). |
| `<Module>/Common/Persistence` | The EF Core context, entities, configurations and migrations.                                                                                                                                                                                                                                                                                                                                                    |
| `Security/Common/Domain`      | Rules that every module uses: the current user, roles, limits, variables and capabilities.                                                                                                                                                                                                                                                                                                                       |
| `Models`                      | Contracts (DTOs), one file each, grouped by module.                                                                                                                                                                                                                                                                                                                                                              |
| `Common`                      | Errors, telemetry, the shared context base, the [object store](object-storage.md) and the integration tests.                                                                                                                                                                                                                                                                                                     |
| `Tools`                       | The [migration tool](tools/migration-tool.md) and a [read-only calendar check](../../dotnet/DayByDay.Tools.Integrations) for developers.                                                                                                                                                                                                                                                                         |

The [architecture tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/ArchitectureTests.cs) enforce this layout. Keep package versions in [Directory.Packages.props](../../Directory.Packages.props) and update lock files when dependencies change.

## Where logic lives

Every behaviour is one command or one query, and its handler holds the whole flow: what is checked, read, decided, changed, recorded and returned. This includes what only an assistant, a sync, the sorting of messages or a notification uses. Each behaviour then has one place to read, test and change, and the web app and MCP cannot drift apart.

| Place                                   | Holds                                                                                                                                    | Never holds                                                       |
| --------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------- |
| `Commands/<Action>`, `Queries/<Action>` | The request and its handler, with the flow. A handler may send other requests: a batch sends one for each item, a sync one for each step | HTTP, MCP or the format of a provider                             |
| `Service`                               | One method for each request, which starts the trace and sends it                                                                         | A decision, a loop or a second request                            |
| Controllers and MCP tools               | One call to a service, with the access, the shape of the input, the texts and the status around it                                       | A rule, a second call, or a value that changes what the call does |
| Workers and middleware in the host      | When something runs and for whom                                                                                                         | What it does                                                      |
| `BusinessRules`                         | Functions that check or decide only from the values they receive                                                                         | The database, the clock or a call to another service              |
| `Persistence` and provider adapters     | Lookups, mappings and steps that several handlers share                                                                                  | A whole behaviour, or a write that only one command makes         |

HTTP handlers and notifications dispatch one service request per action. Limit helpers to pure rules or data access shared by several handlers.

**Every command and query has an HTTP route**, also when the web app does not use it. Only three kinds have none: a step of another command, such as what one channel does with a reply, the work around a request, such as its activity, its idempotency key and the question about the [central memory](../integrations/mcp.md#central-memory), and opening the mailbox to search or organize it, which a browser session cannot do.

The [handler tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/HandlerArchitectureTests.cs) enforce this. They fail when a service decides something or sends two requests, a controller or tool makes two calls, a request has no route, code outside a command saves, or a rule reads something by itself. The two lists of exceptions there give a reason for each entry. When a test fails, move the code. Add to a list only when its reason already holds.

## Add an operation

1. Put it in the feature that owns the data. A new feature is a new project, registered by its `Add…Business()` method.
2. Keep contracts in the owning feature's module. Define separate contracts for create, update and read. Use bounded read projections, UTC instants with a `Utc` suffix and `DateOnly` for plain dates.
3. Put the request and its handler in `Commands/<Action>` or `Queries/<Action>`, with the flow [in the handler](#where-logic-lives). Supporting code goes to `Persistence`, `Projections` or `BusinessRules`, outside those two folders.
4. Add one service method that starts an activity and sends the request, and one route that calls it. Keep content and personal data out of traces. The host accepts 64 KiB in a request, so a route that takes a long text, a batch of them or a file names its own `RequestSizeLimit`.
5. Throw `ApiErrorException` with a stable code for an error the caller can fix, and map the code to text in the [web client](../../apps/web/src/platform/api.ts). For a value that breaks a rule use `ApiErrorException.Rejected`, which names the field and says what the rule allows, without repeating what the caller sent. Assistants [receive both](../integrations/mcp.md#limits-and-errors).
6. For MCP, call the same service method, add the tool to its [scope](../integrations/mcp.md#permissions) and test an allowed and a refused call.
7. Test the rule, the HTTP result and that a second user sees nothing. Then [update the contract](../frontend/README.md#update-the-api-contract).

## Rules

- **Users.** Get the user from `ICurrentUser`. Never compare with a fixed ID and never add behaviour that depends on who the user is. Use `[AdminOnly]` for an administrative route.
- **Providers.** Reach an account through [IAccountProvider or IPlanningProvider](../integrations/README.md#add-a-provider), and messages through [the small interfaces of their channel](../integrations/messages.md#add-a-provider), one for each thing a service can do. Store a provider ID and an external ID, never a name such as Google in a column, route or code.
- **Database.** Use the owning EF Core context. Read with `AsNoTracking`, bounded pages and a stable order. Write once in a transaction with the history entry.
- **Encrypted text.** Questions, answers, their history, messages with their subjects, names and addresses, and the detail and changes of the activity are ciphertext in the database. Read and write them only through their cipher, and search or sort them in memory. A new column of this kind [has four steps](../security/encryption.md#protect-another-text).
- **Results.** A command returns an ID, an etag, a flag or nothing. One that does several things returns a `…Result` or `…Report` that says what it did, such as the outcome of each item of a batch. It never returns the record, which the caller reads with a query.
- **Batches.** Use [Batch](../../dotnet/DayByDay.Common.Infrastructure.ApiErrorHandling/Batch.cs), which runs up to 100 items in order and keeps each failure to its own item. The writes share one operation, so one undo reverses them all.
- **Outside calls.** Never assume success after a timeout, and never repeat a send that may have happened.
- **State.** Do not keep state in the process that must survive or be shared. See the [list](../architecture/README.md#state-kept-in-the-process).
- **Settings.** An admin's run-time setting belongs in [Variables](../../dotnet/DayByDay.Security.Common.Domain/Variables.cs). A host setting is an `ENV_` variable documented in [setup](../setup.md#settings-reference).
