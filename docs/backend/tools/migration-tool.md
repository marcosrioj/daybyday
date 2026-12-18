# Solution folders and migration tool

DayByDay has one local PostgreSQL database. Planning, Security, Automation and Operations each own an EF Core model. Use the [EF wrapper](../../../ef) to inspect or change one model offline. Use the installation command to upgrade all four schemas together. Neither flow needs a tenant identifier or a database catalogue.

## Find the project

The [solution](../../../DayByDay.slnx) follows Querify's convention of grouping projects by module and responsibility. The project directory, project filename without its extension, assembly and root namespace all use the same name. Start with `DayByDay`, include the solution folder names in order and append the specific project name when the folder contains distinct features. For example, `Planning/Business` contains [DayByDay.Planning.Business.TaskItem](../../../dotnet/DayByDay.Planning.Business.TaskItem/DayByDay.Planning.Business.TaskItem.csproj). A project dedicated to `Planning/Common/Persistence` uses `DayByDay.Planning.Common.Persistence`.

| Solution folder                 | Context                                                                                                        | Configuration and history in source control                                                                                                                                              |
| ------------------------------- | -------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Planning/Common/Persistence`   | [PlanningDbContext](../../../dotnet/DayByDay.Planning.Common.Persistence/DbContext/PlanningDbContext.cs)       | [Configurations](../../../dotnet/DayByDay.Planning.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Planning.Common.Persistence/Migrations)     |
| `Security/Common/Persistence`   | [SecurityDbContext](../../../dotnet/DayByDay.Security.Common.Persistence/DbContext/SecurityDbContext.cs)       | [Configurations](../../../dotnet/DayByDay.Security.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Security.Common.Persistence/Migrations)     |
| `Automation/Common/Persistence` | [AutomationDbContext](../../../dotnet/DayByDay.Automation.Common.Persistence/DbContext/AutomationDbContext.cs) | [Configurations](../../../dotnet/DayByDay.Automation.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Automation.Common.Persistence/Migrations) |
| `Operations/Common/Persistence` | [OperationsDbContext](../../../dotnet/DayByDay.Operations.Common.Persistence/DbContext/OperationsDbContext.cs) | [Configurations](../../../dotnet/DayByDay.Operations.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Operations.Common.Persistence/Migrations) |

- `Common/EntityFramework/Core` contains the shared [ModuleDbContext](../../../dotnet/DayByDay.Common.EntityFramework.Core/DbContext/ModuleDbContext.cs). All .NET database operations use EF Core with Npgsql as the PostgreSQL provider. Use LINQ, EF mappings, EF transaction APIs and migration operations. Keep handwritten SQL and direct database commands out of .NET projects.
- `Tools` contains [DayByDay.Tools.Migration](../../../dotnet/DayByDay.Tools.Migration), [DayByDay.Tools.Maintenance](../../../dotnet/DayByDay.Tools.Maintenance) and [DayByDay.Tools.Integrations](../../../dotnet/DayByDay.Tools.Integrations). Migration owns the design-time factories and the database runner. Maintenance handles offline recovery and key rotation. Provider commands run separately.
- `Api` contains [DayByDay.Api.Host](../../../dotnet/DayByDay.Api.Host/Program.cs) and [DayByDay.Api.Mcp](../../../dotnet/DayByDay.Api.Mcp). With `--migrate`, the host runs the migration tool and exits without starting web services. Normal web startup never creates or upgrades tables.
- `Solution Items` exposes shared build settings, the tool manifest, the EF wrapper, Docker files and guides. The [backend conventions](../patterns.md#find-the-owning-project) cover feature and test placement.

Keep source directories under `dotnet/` or `tests/`. When adding a project, select its logical folder with `dotnet sln DayByDay.slnx add <project-path> --solution-folder <folder>`. Check the resulting XML and run the [architecture tests](../../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/ArchitectureTests.cs).

## Prepare EF Core

Run from the checkout root with the SDK in [global.json](../../../global.json). The [tool manifest](../../../dotnet-tools.json) pins the CLI. The [central package file](../../../Directory.Packages.props) pins EF Core, the design package and the PostgreSQL provider.

```sh
dotnet tool restore
dotnet restore DayByDay.slnx --locked-mode
./ef migrations-list Security
./ef migrations-check Security
./ef migrations-script Security
```

Each [design-time factory](../../../dotnet/DayByDay.Tools.Migration/Factories) configures the provider without a connection string. Once tools and dependencies are restored, these commands need no database, Docker installation, vault key or application credentials. The example inspects Security. Choose `Planning`, `Security`, `Automation` or `Operations` with that capitalization. The inspection commands default to Planning when the module is omitted. Run the [local checks](../../execution-guide.md#local-checks) to verify all four snapshots.

| Command                               | Expected result                                                                                                       |
| ------------------------------------- | --------------------------------------------------------------------------------------------------------------------- |
| `./ef migrations-list [Module]`       | Lists source migrations. Applied status can be unavailable because the command uses `--no-connect`.                   |
| `./ef migrations-check [Module]`      | Exits unsuccessfully if the selected model differs from its snapshot.                                                 |
| `./ef migrations-script [Module]`     | Prints idempotent SQL for review. It covers only that context and omits legacy adoption and deployment permissions.   |
| `./ef migrations-add <Module> <Name>` | Writes a migration and designer and refreshes the snapshot in the module's persistence project.                       |
| `./ef database-update`                | Delegates to `./daybyday migrate` for the whole installation. Follow the [release procedure](#apply-a-release) first. |

## Add a migration

1. Identify the owning model, persisted fields, constraints, indexes and required privileges. Review the [change playbook](../../behavior-change-playbook.md) and [recovery process](../../operations/recovery.md). Scaffold a migration only for an intended model change.
2. Update the model and choose a unique name starting with a letter and containing only letters, digits and underscores. For example, after adding a task lookup index, run `./ef migrations-add Planning AddTaskLookupIndex`. Inspect the new files and snapshot in the [Planning migrations folder](../../../dotnet/DayByDay.Planning.Common.Persistence/Migrations).
3. Run `./ef migrations-check Planning` and `./ef migrations-script Planning`, substituting the owning module for other changes. Review destructive operations, locking, index order, encrypted payload handling and whether all operations can run inside the shared transaction. Keep released migrations immutable. Review grants for `dayapp` and `daybackup` in [permissions.sql](../../../devops/local/docker/permissions.sql).
4. Keep the schema's `migrations` marker at version 1 for compatible changes. When a change affects restore compatibility, update the marker, the runner's accepted versions and the [backup utility](../../../devops/local/docker/backup.py) together. If the manifest format changes, review the [signed manifest reader](../../../dotnet/DayByDay.Tools.Integrations/BackupPair.cs). Test an upgrade path for older backups before release.
5. Run the [local checks](../../execution-guide.md#local-checks), native upgrade and restore drills. Review the migration, designer and snapshot together before committing.

## Apply a release

For a new installation, follow [setup](../../operations/README.md). Normal `./daybyday up` runs migrations and applies permissions before starting the web app and backup worker.

For an existing installation, verify a recent backup and [rehearse recovery](../../operations/recovery.md#isolated-restore-drill) before upgrading. Keep the previous release and configuration. Stop the running services and build the release images. To inspect the upgrade separately from startup, use the following sequence from the repository root.

```sh
./daybyday down
./daybyday build
./ef database-update
./daybyday up
./daybyday status
```

`./ef database-update` delegates to `./daybyday migrate`. Both commands use the Compose profile and credential file, require no local .NET SDK with built images and leave the web app and backup worker stopped. Both commands and `up` refuse to migrate while the app or backup worker is running. The next `up` checks the same histories, skips applied migrations and reapplies the deployment permissions.

## Upgrade and recovery guarantees

1. The [installer](../../../devops/local/docker/cli.py) starts PostgreSQL and runs the [Compose](../../../devops/local/docker/compose.yml) migration service as `migrator`. [DatabaseMigrationRunner](../../../dotnet/DayByDay.Tools.Migration/Runners/DatabaseMigrationRunner.cs) coordinates the four contexts on a shared connection and transaction under the PostgreSQL advisory lock used by offline maintenance.
2. For an original version 1 installation without EF histories, a read-only [catalogue context](../../../dotnet/DayByDay.Tools.Migration/Runners/SchemaCatalogDbContext.cs) compares PostgreSQL metadata with each module's initial migration operations. It checks required columns, data types, nullability, constraint names and types, and index names. The runner records each validated baseline in that schema's `ef_migrations` table. The [original SQL](../../../tests/fixtures/legacy/001.sql) is a disposable test fixture.
3. For a managed installation, all four histories must exist. Each must contain an uninterrupted prefix of its module's ordered migration IDs. The runner calls `Database.MigrateAsync` for each context and verifies the final history and backup marker before committing. A clean install applies all migrations. An adopted database applies the remaining changes, including the Planning outbox index. Model drift, partial histories, unknown versions or a migration failure prevent the transaction from committing.
4. After the migration transaction commits, the separate Compose `permissions` service runs [permissions.sql](../../../devops/local/docker/permissions.sql) as `migrator` to apply grants and install the function used for exclusive offline key rotation. [roles.sql](../../../devops/local/docker/roles.sql) handles role creation during initial database setup. Calling the host with `--migrate` alone skips the permissions step.

The upgrade preserves encrypted planning records. The Security migration deliberately revokes the original single-purpose key and creates `security.mcp_grants`. To reconnect a client, review the [new scopes](../../integrations/mcp.md#permission-scopes) and issue a new key after startup.

Each schema keeps its applied EF IDs in `ef_migrations` and its backup compatibility version in `migrations`. The target release recreates both tables in every schema. Data-only backups exclude all eight tables and the MCP grant.

If an update fails, leave the app and backup worker stopped. A failed EF transaction rolls back the schema changes across all four modules. A permissions failure can occur after those changes commit. Check the release, backup format, migration history and privileges, then correct the cause and rerun `./daybyday migrate`. Never erase history or reset a volume to force an upgrade.

For rollback across the introduction of EF histories, use the previous release with a verified pre-upgrade backup in a fresh destination. Keep the old backup worker off the upgraded database because it could include EF history in a data-only backup. See [upgrade and rollback](../../operations/README.md#upgrade-the-application).

The [native test](../../../tests/native.sh) runs [migration checks](../../../tests/migrations.sh) against a temporary PostgreSQL cluster. The checks cover a fresh installation, transaction rollback, upgrade from version 1, replay, unchanged stored bytes and rejection of unknown versions. The [Compose drill](../../../devops/local/docker/test-compose.py) exercises the deployment command, normal startup and an isolated restore.
