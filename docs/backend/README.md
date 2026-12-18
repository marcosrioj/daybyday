# Backend and API contracts

The [host entry point](../../dotnet/DayByDay.Api.Host/Program.cs) starts the web application or runs a requested offline operation. The project targets the [.NET 11.0.101 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0), runtime 11.0.1, [C# 15](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-versioning), EF Core 11.0.1 and [Npgsql EF 11.0.0](https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL/11.0.0). Restore and build check the target frameworks and package versions in [Directory.Packages.props](../../Directory.Packages.props). The frontend [npm lockfile](../../apps/web/package-lock.json) pins React and React DOM 19.3.1. See the [React version reference](https://react.dev/versions).

Use the [backend patterns guide](patterns.md) to find a feature in the solution and add an operation. For database changes, follow the [migration tool guide](tools/migration-tool.md).

## How a task is created

1. Unlock the vault and [connect Google Tasks and Google Calendar](../integrations/google-calendar.md). The web client calls `GET /api/planning/google-tasks` to load Google lists and tasks. Without a connection, the response contains `connected: false` and empty arrays. The app does not save offline edits.
2. Send `POST /api/planning/google-tasks` with a selected list ID or Google's `@default` alias. This synthetic request creates a task in the connected account. Use a disposable account when testing.

   ```json
   {
     "listId": "@default",
     "title": "Read the guide",
     "description": "",
     "dueDate": "2026-12-18",
     "completed": false
   }
   ```

   The [OpenAPI document](openapi.json) describes field formats and operations. Reading the live document at `/api/openapi/v1.json` requires an unlocked vault.

3. [LocalAccessMiddleware](../../dotnet/DayByDay.Api.Host/Middleware/LocalAccessMiddleware.cs) checks TLS, Host, Origin, the session cookie and the CSRF token for this request. `GET /api/session` supplies `csrf` and the session state. Preserve cookies and send the token as `X-CSRF` on REST writes. Refresh the session state after authentication. Keep real token and cookie values out of client examples.
4. [GoogleTasksController](../../dotnet/DayByDay.Planning.Business.TaskItem/Controllers/GoogleTasksController.cs) calls [GoogleTasksService](../../dotnet/DayByDay.Planning.Business.TaskItem/Service/GoogleTasksService.cs), which dispatches the [create command](../../dotnet/DayByDay.Planning.Business.TaskItem/Commands/CreateGoogleTask/CreateGoogleTaskCommandHandler.cs). The [Google Tasks adapter](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleTasks.cs) accepts a nonblank title up to 1,024 characters and a description up to 8,192 characters. It maps a [Google task](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks) due date to `DateOnly`. A title edit or completion toggle omits the unchanged date from the Google PATCH, preserving any time set in Google Tasks. Send `null` to clear an existing date.
5. HTTP 200 returns the Google-assigned ID as a JSON string. Refresh the list after a write. If the response is lost, check Google before retrying. A second creation request can create a duplicate.

### Edit or delete a task

Send `PUT /api/planning/google-tasks/{id}` with the original list ID, the editable fields and the current `etag`. For `DELETE /api/planning/google-tasks/{id}?listId=...`, send the tag in the `If-Match` header. The adapter checks the current record, rejects assigned tasks and forwards `If-Match` to Google on updates and deletes. On HTTP 409, refresh and reconcile the record. The API does not move tasks between lists or change their parent.

The adapter follows Google's [list pages](https://developers.google.com/workspace/tasks/reference/rest/v1/tasklists/list) and [task pages](https://developers.google.com/workspace/tasks/reference/rest/v1/tasks/list), including completed, hidden and assigned tasks. Reads fail if they exceed 100 lists, 5,000 tasks or 50 pages per collection. A failed read cannot supply partial totals to the routines.

### Calendar and older installations

The [Calendar adapter](../../dotnet/DayByDay.Planning.Business.TaskItem/Google/GoogleCalendar.cs) handles `/api/planning/calendar` independently of Google Tasks. It reads the primary calendar for a bounded date range and time zone. Google expands recurrences. Updates and deletions target the selected occurrence.

The installed app has no local `/api/planning/tasks` or `/api/planning/today` routes. Legacy encrypted records and their history stay in the existing database and backups. The switch to Google neither uploads nor deletes them. The [native harness](../../tests/native.sh) can exercise encrypted task persistence and approvals with synthetic records. Its [fixture guard](../../dotnet/DayByDay.Planning.Business.TaskItem/LocalTaskFixture.cs) requires the dedicated temporary PostgreSQL cluster and configuration outside Docker. Setting `DAY_TEST_LOCAL_TASKS=1` alone is insufficient. The fixture never appears in OpenAPI and rejects retired item kinds.

## Response contracts

- **Errors.** The [error middleware](../../dotnet/DayByDay.Api.Host/Middleware/ApiErrorHandlingMiddleware.cs) returns stable codes in `errorCode` and `messageError`, with a UUID in `data.correlation`. The [English-language frontend](../../apps/web/src/platform/api.ts) selects its own message by known code and HTTP status. Structural validation uses 400, session rejection 401, origin or CSRF rejection 403, missing records 404, conflicts 409, business rules 422 and rate limiting 429. Unexpected failures return a generic code and correlation ID. Kestrel, SignalR and MCP may return protocol-specific responses.
- **Queued work.** `POST /api/automation/routines/{id}/run` takes a request ID and `simulate`. `POST /api/operations/backups` queues a backup. Both return HTTP 202 with a correlation UUID. `GET /api/automation/runs` returns up to 100 runs. Real runs read Google Tasks and save counts in the run summary. They never reschedule tasks. Approving an older local proposal returns HTTP 409.
- **Vault creation.** `POST /api/session/setup` sets the session cookie and returns the [initial MCP key](../integrations/mcp.md#first-vault-key) once as a JSON string. The setup handler saves the owner envelope and protected grant in one EF Core transaction. Only the cookie carries the session token. `POST /api/session/unlock` still returns a boolean. [WebAuthn](../security/webauthn.md) proof uses its own contract.
- **Key management.** [DayByDay.Security.Business.McpGrant](../../dotnet/DayByDay.Security.Business.McpGrant) exposes `GET /api/mcp-access` for the current grant and `POST /api/mcp-access` to issue, replace or revoke a key. The write returns a JSON string containing the new key once, or `""` on revocation.
- **MCP calls.** [DayByDay.Api.Mcp](../../dotnet/DayByDay.Api.Mcp) handles JSON-RPC on `POST /api/mcp`. It requires the Bearer key and an unlocked vault. The adapter exposes the Vancouver date and scoped automation tools. A Bearer key grants no access to Google records or private run summaries. See the [MCP guide](../integrations/mcp.md) for scopes, arguments and effects.
- **Optional remote endpoint.** [McpIngress](../../dotnet/DayByDay.Api.Host/Configuration/McpIngress.cs) enables the private HTTP listener only with a configured hostname. It checks the raw target, method, hostname, forwarded protocol, client IP, origin and absence of cookies before dispatch. Only the MCP POST is allowed on the MCP listener. The separate [browser listener](../../dotnet/DayByDay.Api.Host/Configuration/AccessIngress.cs) also requires a configured Cloudflare Access policy and validates the signed application token before handling permitted web routes. The local HTTPS listener rejects forwarded requests. The [tunnel guide](../integrations/cloudflare-tunnel.md) covers routing and trust assumptions.

## Persistence and installation

All REST controllers, including session and WebAuthn controllers, call services that dispatch commands and queries through MediatR. The features run in one web process. All .NET database access uses EF Core with the Npgsql provider. Each module owns its model, migrations and snapshot in its persistence project.

| EF Core context                                                                                             | Data owned by the module                                      | Migration history          |
| ----------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------- | -------------------------- |
| [PlanningDbContext](../../dotnet/DayByDay.Planning.Common.Persistence/DbContext/PlanningDbContext.cs)       | Legacy encrypted items, revisions and the notification outbox | `planning.ef_migrations`   |
| [AutomationDbContext](../../dotnet/DayByDay.Automation.Common.Persistence/DbContext/AutomationDbContext.cs) | Routines and runs                                             | `automation.ef_migrations` |
| [SecurityDbContext](../../dotnet/DayByDay.Security.Common.Persistence/DbContext/SecurityDbContext.cs)       | Owner envelope, MCP grant and security audit events           | `security.ef_migrations`   |
| [OperationsDbContext](../../dotnet/DayByDay.Operations.Common.Persistence/DbContext/OperationsDbContext.cs) | Vault lock requests and backup jobs                           | `operations.ef_migrations` |

Google owns current task and calendar records. Automation stores the run status and summary locally. A simulation uses synthetic data. The [scheduler design](../architecture/README.md#scheduling) explains retries and failure handling.

During `./daybyday up`, the installer runs `DatabaseMigrationRunner` from [DayByDay.Tools.Migration](../../dotnet/DayByDay.Tools.Migration) as `migrator`. A PostgreSQL advisory lock and one transaction cover adoption of existing version 1 databases and pending EF migrations across all four schemas. Each schema retains its own `migrations` row with `version = 1` for backup and restore compatibility. After the transaction commits, the separate `permissions` service applies [database grants and the offline rotation function](../../devops/local/docker/permissions.sql) before the web host and backup worker start.

For a standalone update, stop the app and backup worker, build the current images and run `./daybyday migrate`. The [EF wrapper](../../ef) routes `./ef database-update` through the same command. The runner rejects unknown versions and incomplete histories. Never use `EnsureCreated` or manually edit a live volume. See the [migration tool guide](tools/migration-tool.md) for version checks and upgrades, and the [operations guide](../operations/README.md#upgrade-the-application) for major version changes and rollback.
