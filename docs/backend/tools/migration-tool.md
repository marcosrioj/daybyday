# Solution folders and migration tool

DayByDay has one local PostgreSQL database. Security, Automation and Knowledge each own an EF Core model. Use the [EF wrapper](../../../ef) to inspect or change one model offline. Use the installation command to upgrade all three schemas together. Neither flow needs a tenant identifier or a database catalogue.

## Find the project

The [solution](../../../DayByDay.slnx) follows Querify's convention of grouping projects by module and responsibility. The project directory, project filename without its extension, assembly and root namespace all use the same name. Start with `DayByDay`, include the solution folder names in order and append the specific project name when the folder contains distinct features. For example, `Planning/Business` contains [DayByDay.Planning.Business.TaskItem](../../../dotnet/DayByDay.Planning.Business.TaskItem/DayByDay.Planning.Business.TaskItem.csproj). The Automation persistence project uses `DayByDay.Automation.Common.Persistence`.

| Solution folder                 | Context                                                                                                        | Configuration and history in source control                                                                                                                                              |
| ------------------------------- | -------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Knowledge/Common/Persistence`  | [KnowledgeDbContext](../../../dotnet/DayByDay.Knowledge.Common.Persistence/DbContext/KnowledgeDbContext.cs)    | [Configurations](../../../dotnet/DayByDay.Knowledge.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Knowledge.Common.Persistence/Migrations)   |
| `Security/Common/Persistence`   | [SecurityDbContext](../../../dotnet/DayByDay.Security.Common.Persistence/DbContext/SecurityDbContext.cs)       | [Configurations](../../../dotnet/DayByDay.Security.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Security.Common.Persistence/Migrations)     |
| `Automation/Common/Persistence` | [AutomationDbContext](../../../dotnet/DayByDay.Automation.Common.Persistence/DbContext/AutomationDbContext.cs) | [Configurations](../../../dotnet/DayByDay.Automation.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Automation.Common.Persistence/Migrations) |

- `Common/EntityFramework/Core` contains the shared [ModuleDbContext](../../../dotnet/DayByDay.Common.EntityFramework.Core/DbContext/ModuleDbContext.cs). All .NET database operations use EF Core with Npgsql as the PostgreSQL provider. Use LINQ, EF mappings, EF transaction APIs and migration operations. Keep handwritten SQL and direct database commands out of .NET projects.
- `Tools` contains [DayByDay.Tools.Migration](../../../dotnet/DayByDay.Tools.Migration) and [DayByDay.Tools.Integrations](../../../dotnet/DayByDay.Tools.Integrations). Migration owns the design-time factories and the database runner. Provider commands run separately.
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

Each [design-time factory](../../../dotnet/DayByDay.Tools.Migration/Factories) configures the provider without a connection string. Once tools and dependencies are restored, these commands need no database, Docker installation or application credentials. The commands accept `Security`, `Automation` or `Knowledge`. Automation is the default. Run the [local checks](../../execution-guide.md#local-checks) for all three snapshots.

| Command                               | Expected result                                                                                                       |
| ------------------------------------- | --------------------------------------------------------------------------------------------------------------------- |
| `./ef migrations-list [Module]`       | Lists source migrations. Applied status can be unavailable because the command uses `--no-connect`.                   |
| `./ef migrations-check [Module]`      | Exits unsuccessfully if the selected model differs from its snapshot.                                                 |
| `./ef migrations-script [Module]`     | Prints idempotent SQL for review. It covers only that context and omits the deployment permission step.               |
| `./ef migrations-add <Module> <Name>` | Writes a migration and designer and refreshes the snapshot in the module's persistence project.                       |
| `./ef database-update`                | Delegates to `./daybyday migrate` for the whole installation. Follow the [release procedure](#apply-a-release) first. |

## Add a migration

1. Identify the owning model, persisted fields, constraints, indexes and required privileges. Review the [change playbook](../../behavior-change-playbook.md) and [recovery process](../../operations/recovery.md). Scaffold a migration only for an intended model change.
2. Update the model and use a unique name starting with a letter. For an intended activity index change, run `./ef migrations-add Security AddActivityIndex`. Inspect the migration, its designer and the model snapshot together.
3. Run `./ef migrations-check Security` and `./ef migrations-script Security`, substituting the owning module. Review destructive changes, ordering, locking and transaction support. Keep released migrations immutable. Review runtime access in [permissions.sql](../../../devops/local/docker/permissions.sql).
4. Keep the schema's `migrations` marker at version 2 for compatible changes. Test fresh installs, repeated deployments, model drift, [exports and restore](../../operations/recovery.md) before releasing. Review version compatibility separately if the format changes.

## Apply a release

Use [setup](../../operations/README.md) for installation and updates. To upgrade a compatible installation separately, check a current backup first, then run these commands.

```sh
./daybyday build
./daybyday down
./ef database-update
./daybyday up
./daybyday doctor
```

`./ef database-update` delegates to `./daybyday migrate`. Both use the existing volume, require the browser and tunnel services stopped and leave them stopped. Startup repeats migration and grants. Never pipe a generated review script into production.

## Convert existing question tags

Use the [normal update](../../operations/README.md#daily-operation) after a private export. The migration runner upgrades the format 2 layout from `92c1e8b` without changing question IDs, timestamps or revisions. Existing clients continue to use names.

1. `AddRelatedTags` creates `knowledge.tags` and `knowledge.question_tags` alongside the earlier array.
2. The [offline conversion](../../../dotnet/DayByDay.Tools.Migration/Runners/QuestionTagUpgrade.cs) reads at most 200 questions at a time, reuses tag IDs across batches and saves the position of each name. It shares the deployment transaction. A failure rolls back the changes.
3. `RemoveQuestionTagArrays` removes the old index and column. A fresh database has no rows to copy. Repeat updates skip the conversion. The [grants](../../../devops/local/docker/permissions.sql) allow the runtime to read, insert and delete tags and links without renaming shared tags.

**Use the deployment runner for upgrades.** The review script shows schema changes only. Running it directly would drop the array without copying the data. To roll back, restore the pre-upgrade export with its matching checkout following the [recovery guide](../../operations/recovery.md#return-to-the-previous-release). The [native drill](../../../tests/native.sh) reconstructs the previous projection from the new links and compares it with synthetic originals.

## Activity changes

The [Security migration](../../../dotnet/DayByDay.Security.Common.Persistence/Migrations/20261218204741_ActivityChanges.cs) adds nullable `changes_json` to `security.activity`. Existing entries keep their original values and have no comparison. Follow the [normal update](../../operations/README.md#daily-operation) so the permissions service also grants the runtime role column-level update access when finishing an MCP call. The [native drill](../../../tests/native.sh) checks the previous schema, existing rows and grants. Take an export before updating. Rolling back the column alone discards the comparisons.

## Settings backup privileges

The [Settings restore](../../operations/recovery.md#restore-from-settings) uses the existing three EF models. The [permission step](../../../devops/local/docker/permissions.sql) adds `DELETE` on `automation.runs`, `automation.routines` and `security.activity` to the runtime role. Knowledge already permits deletion on its three tables. The runtime role cannot truncate tables or delete migration records. A browser restore leaves EF histories and the format markers intact.

## Upgrade and recovery guarantees

1. [PostgreSQL initialization](../../../devops/local/docker/postgres.sh) creates the database and [roles](../../../devops/local/docker/roles.sql) on a private socket. Peer authentication maps the two application UIDs to `migrator` and `dayapp`. The [Compose migrator](../../../devops/local/docker/compose.yml) runs as UID 22017.
2. The [migration runner](../../../dotnet/DayByDay.Tools.Migration/Runners/DatabaseMigrationRunner.cs) uses a shared connection, transaction and advisory lock. The [catalogue context](../../../dotnet/DayByDay.Tools.Migration/Runners/SchemaCatalogDbContext.cs) inspects all three schemas. A fresh database runs the EF histories in order. Only current format 2 installations with complete, known history prefixes may upgrade. Model drift, missing markers and unknown versions stop migration. The runner verifies all histories and markers before committing.
3. After EF commits, the separate `permissions` service grants runtime access. The host's `--migrate` mode alone skips this step. Production startup performs no DDL.
4. A format 2 installation or export with just the original Security and Automation schemas can add Knowledge during a normal update. The migration runner creates the new schema in the same transaction, without changing earlier rows. If a schema is partially present, verify its history and marker before retrying. A completely absent Knowledge schema is indistinguishable from a pre-Questions database. Always preserve an export before upgrading. The [native drill](../../../tests/native.sh) checks a two-schema upgrade with existing records and refusal of an incomplete original database.
5. This is a new installation format. Format 1 data cannot be read as plaintext. The [recreation flow](../../operations/recovery.md#start-a-new-database) keeps those volumes offline. Earlier Planning and Operations migration sources remain historical records outside the active solution. No Planning or Operations schema is deployed.
