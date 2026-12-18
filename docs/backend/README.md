# Backend and API contracts

The [host entry point](../../dotnet/DayByDay.Api.Host/Program.cs) starts the web application or runs a requested offline operation. The project targets the [.NET 11.0.101 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0), runtime 11.0.1, [C# 15](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-versioning), EF Core 11.0.1 and [Npgsql EF 11.0.0](https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL/11.0.0). Restore and build check the target frameworks and package versions in [Directory.Packages.props](../../Directory.Packages.props). The frontend [npm lockfile](../../apps/web/package-lock.json) pins React and React DOM 19.3.1. See the [React version reference](https://react.dev/versions).

Use the [backend patterns guide](patterns.md) to find a feature in the solution and add an operation. For database changes, follow the [migration tool guide](tools/migration-tool.md).

## How a task is created

1. With the vault unlocked, the web client sends `POST /api/planning/tasks`. The minimum payload contains the draft's `id` and `title`. The web client generates a version 4 UUID. This synthetic example also sets a date without a time.

   ```json
   {
     "id": "260f8dbd-48ce-4f67-bb51-acd13aa1cc8e",
     "title": "Read the guide",
     "dueDate": "2026-12-18"
   }
   ```

   The [OpenAPI document](openapi.json) describes field formats, optional values and the other operations. Reading the live document at `/api/openapi/v1.json` requires an unlocked vault.

2. [LocalAccessMiddleware](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) checks TLS, Host, Origin, the session cookie and the CSRF token for this request. `GET /api/session` supplies `csrf` and the session state. Preserve cookies and send the token as `X-CSRF` on REST writes. Refresh the session state after authentication. Keep real token and cookie values out of client examples.
3. [TaskItemController](../../dotnet/DayByDay.Planning.Business.TaskItem/Controllers/TaskItemController.cs) calls [TaskItemService](../../dotnet/DayByDay.Planning.Business.TaskItem/Service/TaskItemService.cs), which dispatches the [create command](../../dotnet/DayByDay.Planning.Business.TaskItem/Commands/CreateTaskItem/TaskItemsCreateTaskItemCommandHandler.cs). [TaskRules](../../dotnet/DayByDay.Planning.Common.Domain/BusinessRules/TaskItem/TaskRules.cs) checks dates, kind, limits and recurrence. The handler normalizes instants to UTC and encrypts `TaskItemContent` with the UUID and revision bound to the encryption context. [PlanningDbContext](../../dotnet/DayByDay.Planning.Common.Persistence/DbContext/PlanningDbContext.cs) checks invariants and saves the item and outbox entry in one EF transaction.
4. HTTP 201 returns the UUID. Retrying the identical draft while the first revision is still current returns the same ID. If the version or contents differ, read the current record and review the 409 conflict. `PUT /api/planning/tasks/{id}` requires the matching ID and current version. The [update handler](../../dotnet/DayByDay.Planning.Business.TaskItem/Commands/UpdateTaskItem/TaskItemsUpdateTaskItemCommandHandler.cs) encrypts the previous revision under a separate history context and returns the ID with HTTP 200.
5. The Watchdog sends an invalidation through the authenticated `/hub` connection without sending task content. `GET /api/planning/tasks?offset=0&limit=200` uses a minimal projection ordered by creation time and ID with tracking disabled. Each page requires authorization and is decrypted in memory. `GET /api/planning/tasks/{id}/history` returns up to 100 earlier revisions. The [HTTP checks](../../tests/http_checks.py) exercise this flow end to end.

## Response contracts

- **Errors.** The [error middleware](../../dotnet/DayByDay.Api.Host/Middleware/ApiErrorHandlingMiddleware.cs) returns stable codes in `errorCode` and `messageError`, with a UUID in `data.correlation`. The [English-language frontend](../../apps/web/src/platform/api.ts) selects its own message by known code and HTTP status. Structural validation uses 400, session rejection 401, origin or CSRF rejection 403, missing records 404, conflicts 409, business rules 422 and rate limiting 429. Unexpected failures return a generic code and correlation ID. Kestrel, SignalR and MCP may return protocol-specific responses.
- **Queued work.** `POST /api/automation/routines/{id}/run` takes a request ID and `simulate`. `POST /api/operations/backups` queues a backup. Both return HTTP 202 with a correlation UUID. `GET /api/automation/runs` returns up to 100 runs. Approve, reject and cancel are separate actions on the run resource.
- **Vault creation.** `POST /api/session/setup` sets the session cookie and returns the [initial MCP key](../integrations/mcp.md#first-vault-key) once as a JSON string. The setup handler saves the owner envelope and protected grant in one EF Core transaction. Only the cookie carries the session token. `POST /api/session/unlock` still returns a boolean. [WebAuthn](../security/webauthn.md) proof uses its own contract.
- **Key management.** [DayByDay.Security.Business.McpGrant](../../dotnet/DayByDay.Security.Business.McpGrant) exposes `GET /api/mcp-access` for the current grant and `POST /api/mcp-access` to issue, replace or revoke a key. The write returns a JSON string containing the new key once, or `""` on revocation.
- **MCP calls.** [DayByDay.Api.Mcp](../../dotnet/DayByDay.Api.Mcp) handles JSON-RPC on `POST /api/mcp`. It requires the Bearer key and an unlocked vault. The adapter calls Planning and Automation services through the same command and query paths as the REST controllers. See the [MCP guide](../integrations/mcp.md) for scopes, arguments and effects.
- **Optional remote endpoint.** [McpIngress](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) enables the private HTTP listener only with a configured hostname. It checks the raw target, method, hostname, forwarded protocol, client IP, origin and absence of cookies before dispatch. Only the MCP POST is allowed. The local HTTPS listener rejects forwarded requests. The [tunnel guide](../integrations/cloudflare-tunnel.md) covers routing and trust assumptions.

## Persistence and installation

All REST controllers, including session and WebAuthn controllers, call services that dispatch commands and queries through MediatR. The features run in one web process. All .NET database access uses EF Core with the Npgsql provider. Each module owns its model, migrations and snapshot in its persistence project.

| EF Core context                                                                                             | Data owned by the module                             | Migration history          |
| ----------------------------------------------------------------------------------------------------------- | ---------------------------------------------------- | -------------------------- |
| [PlanningDbContext](../../dotnet/DayByDay.Planning.Common.Persistence/DbContext/PlanningDbContext.cs)       | Tasks, earlier revisions and the notification outbox | `planning.ef_migrations`   |
| [AutomationDbContext](../../dotnet/DayByDay.Automation.Common.Persistence/DbContext/AutomationDbContext.cs) | Routines and runs                                    | `automation.ef_migrations` |
| [SecurityDbContext](../../dotnet/DayByDay.Security.Common.Persistence/DbContext/SecurityDbContext.cs)       | Owner envelope, MCP grant and security audit events  | `security.ef_migrations`   |
| [OperationsDbContext](../../dotnet/DayByDay.Operations.Common.Persistence/DbContext/OperationsDbContext.cs) | Vault lock requests and backup jobs                  | `operations.ef_migrations` |

When a run changes tasks, Planning and Automation share one connection and transaction. Task changes, their outbox entries and the run status commit together. The [scheduler design](../architecture/README.md#scheduling) explains retries and failure handling.

During `./daybyday up`, the installer runs `DatabaseMigrationRunner` from [DayByDay.Tools.Migration](../../dotnet/DayByDay.Tools.Migration) as `migrator`. A PostgreSQL advisory lock and one transaction cover adoption of existing version 1 databases and pending EF migrations across all four schemas. Each schema retains its own `migrations` row with `version = 1` for backup and restore compatibility. After the transaction commits, the separate `permissions` service applies [database grants and the offline rotation function](../../devops/local/docker/permissions.sql) before the web host and backup worker start.

For a standalone update, stop the app and backup worker, build the current images and run `./daybyday migrate`. The [EF wrapper](../../ef) routes `./ef database-update` through the same command. The runner rejects unknown versions and incomplete histories. Never use `EnsureCreated` or manually edit a live volume. See the [migration tool guide](tools/migration-tool.md) for version checks and upgrades, and the [operations guide](../operations/README.md#upgrade-the-application) for major version changes and rollback.
