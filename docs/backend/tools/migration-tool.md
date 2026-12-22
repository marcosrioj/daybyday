# Solution folders and migration tool

DayByDay has one local PostgreSQL database. Security, Knowledge and Planning each own an EF Core model. Use the [EF wrapper](../../../ef) to inspect or change one model offline. Use the installation command to upgrade both schemas together. Neither flow needs a tenant identifier or a database catalogue.

## Find the project

The [solution](../../../DayByDay.slnx) groups projects by module and responsibility. The project directory, project filename without its extension, assembly and root namespace all use the same name. Start with `DayByDay`, include the solution folder names in order and append the specific project name when the folder contains distinct features. For example, `Planning/Business` contains [DayByDay.Planning.Business.TaskItem](../../../dotnet/DayByDay.Planning.Business.TaskItem/DayByDay.Planning.Business.TaskItem.csproj).

| Solution folder                | Context                                                                                                     | Configuration and history in source control                                                                                                                                            |
| ------------------------------ | ----------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Knowledge/Common/Persistence` | [KnowledgeDbContext](../../../dotnet/DayByDay.Knowledge.Common.Persistence/DbContext/KnowledgeDbContext.cs) | [Configurations](../../../dotnet/DayByDay.Knowledge.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Knowledge.Common.Persistence/Migrations) |
| `Planning/Common/Persistence`  | [PlanningDbContext](../../../dotnet/DayByDay.Planning.Common.Persistence/DbContext/PlanningDbContext.cs)    | [Configurations](../../../dotnet/DayByDay.Planning.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Planning.Common.Persistence/Migrations)   |
| `Security/Common/Persistence`  | [SecurityDbContext](../../../dotnet/DayByDay.Security.Common.Persistence/DbContext/SecurityDbContext.cs)    | [Configurations](../../../dotnet/DayByDay.Security.Common.Persistence/Configurations) and [migrations and snapshot](../../../dotnet/DayByDay.Security.Common.Persistence/Migrations)   |

- `Common/EntityFramework/Core` contains the shared [ModuleDbContext](../../../dotnet/DayByDay.Common.EntityFramework.Core/DbContext/ModuleDbContext.cs). All .NET database operations use EF Core with Npgsql as the PostgreSQL provider. Use LINQ, EF mappings, EF transaction APIs and migration operations. Keep handwritten SQL and direct database commands out of .NET projects.
- `Tools` contains [DayByDay.Tools.Migration](../../../dotnet/DayByDay.Tools.Migration) and [DayByDay.Tools.Integrations](../../../dotnet/DayByDay.Tools.Integrations). Migration owns the design-time factories and the database runner. Provider commands run separately.
- `Api` contains [DayByDay.Api.Host](../../../dotnet/DayByDay.Api.Host/Program.cs) and [DayByDay.Api.Mcp](../../../dotnet/DayByDay.Api.Mcp). With `--migrate`, the host runs the migration tool and exits without starting web services. Normal web startup never creates or upgrades tables. The same offline switch also serves the file tools of the `files` Compose service: `--export-store` (write a tar of every stored object to standard output) and `--import-store` (read such a tar from standard input). They run as the restricted `dayapp` role and need no schema change.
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

Each [design-time factory](../../../dotnet/DayByDay.Tools.Migration/Factories) configures the provider without a connection string. Once tools and dependencies are restored, these commands need no database, Docker installation or application credentials. The commands accept `Security` (default) or `Knowledge`. Run the [local checks](../../execution-guide.md#local-checks) for both snapshots.

| Command                               | Expected result                                                                                                       |
| ------------------------------------- | --------------------------------------------------------------------------------------------------------------------- |
| `./ef migrations-list [Module]`       | Lists source migrations. Applied status can be unavailable because the command uses `--no-connect`.                   |
| `./ef migrations-check [Module]`      | Exits unsuccessfully if the selected model differs from its snapshot.                                                 |
| `./ef migrations-script [Module]`     | Prints idempotent SQL for review. It covers only that context and omits the deployment permission step.               |
| `./ef migrations-add [Module] <Name>` | Writes a migration and designer and refreshes the snapshot in the module's persistence project.                       |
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
3. `RemoveQuestionTagArrays` removes the old index and column. A fresh database has no rows to copy. Repeat updates skip the conversion. The [grants](../../../devops/local/docker/permissions.sql) allow the runtime to read, insert and delete tags and links.

**Use the deployment runner for upgrades.** The review script shows schema changes only. Running it directly would drop the array without copying the data. To roll back, restore the pre-upgrade export with its matching checkout following the [recovery guide](../../operations/recovery.md#return-to-the-previous-release). The [native drill](../../../tests/native.sh) reconstructs the previous projection from the new links and compares it with synthetic originals.

### Shared tag privileges

[Renaming a tag](../../business/questions.md#share-a-tag-across-questions) requires the column grant `UPDATE (name)` on `knowledge.tags`. Apply the [normal update](../../operations/README.md#daily-operation) to run the permissions step. No schema migration or new backup format is required. The runtime cannot update tag IDs or link columns. The [native checks](../../../tests/native.sh) verify the grant on fresh and upgraded databases.

## Planning data and question history

- The `planning` schema holds task lists, tasks, checklist items, calendars, events, attachments and record history. Its first migration, `InitialPlanning`, creates the tables and the `migrations` marker at version 2. An earlier planning migration set was retired before release, so a database never has two histories.
- `20261221161529_QuestionHistory` adds `knowledge.question_versions`. It is an additive Knowledge migration with no data conversion, so a backup from before it stays valid and restores with empty question history.
- Both migrations are additive. Run the [normal update](../../operations/README.md#daily-operation). The [grants](../../../devops/local/docker/permissions.sql) give the runtime read, insert and delete on every planning table, update only on the columns an edit changes (never `id`, `user_id` or `created_utc`), and `UPDATE (undone_utc)` on the two history tables. [native.sh](../../../tests/native.sh) checks these privileges.
- `FoldedSearchColumns` (one in Knowledge, one in Planning) adds stored generated columns that hold the text without accents: `question_folded` and `answer_folded` on `knowledge.questions`, `title_folded` and `description_folded` on `planning.tasks`. A search that ignores accents reads them instead of translating every row, which took 4.5 s at 100,000 questions and now takes about 60 ms. PostgreSQL fills the columns when the migration runs, so existing rows need no conversion. No code writes them, the grants stay as they are and the Settings archive neither carries nor needs them. The table of letters is [AccentFold](../../../dotnet/DayByDay.Common.EntityFramework.Core/Text/AccentFold.cs). A change to it needs a new migration, because the generation expression spells the table out.
- `SyncEngine` (Planning) adds `planning.sync_queue` (one row per record waiting to be pushed or in conflict, with the retry state and a copy of Google's version), `planning.sync_cursors` and `planning.sync_channels` (the watch channel ID and a SHA-256 hash of its secret), and `push_truncated` on tasks and events. The runtime role may update only the retry and state columns of those tables, and `token_hash` and `record_id` stay fixed. `tests/native.sh` checks these grants. The Settings archive carries none of the sync tables: a restore rebuilds them.
- Check the model with `./ef migrations-check Planning` and `./ef migrations-check Knowledge`.
- `OAuthServer` (Security) adds `security.oauth_clients`, `oauth_requests`, `oauth_grants`, `oauth_codes`, `oauth_tokens` and `oauth_audit`. Codes and tokens are stored as SHA-256 hashes. The runtime role may update only `last_used_utc` and `revoked_utc` on grants, `last_used_utc` on clients and `used_utc` on codes and tokens, so a grant's scopes, user and client never change in place. `tests/native.sh` checks these grants and undoes the migration in its upgrade fixture. The Settings archive carries none of these tables.
- The existing Google data is not converted by a migration. Import it from **Settings → Google** or `POST /api/planning/sync/import`, which reads Google at run time and can be repeated. See [Import from Google](../../integrations/google-calendar.md#import-from-google).
- `20261222014017_AttachmentStorage` (Planning) adds the nullable `storage_key` to `planning.attachments`, makes `content` nullable and adds the check `attachments_bytes_in_one_place` (the bytes are in the database or in the [object store](../object-storage.md), never both and never neither). Existing rows keep their bytes until **Admin → Storage → Move** moves them. The runtime role may update only `storage_key` and `content` on that table, and `tests/native.sh` checks it. The Settings archive is unchanged: it still carries attachment bytes.
- `20261222014921_Variables` (Security) adds `security.variables`, one row for each [Admin variable](../../operations/admin.md#variables) the owner saved (`name`, `value`, `updated_utc`, `updated_by`). The runtime role may insert, delete and update `value`, `updated_utc` and `updated_by`. Nothing is seeded, so the table starts empty and every variable keeps its default or its environment value. The Settings archive carries no variables, and `tests/native.sh` undoes the migration in its upgrade fixture.
- `20261222033058_PrivateState` (Security) moves the private files into the database and drops `security.openai_keys`, because the one OpenAI key is now an environment variable. `security.user_documents` holds one text document for each user and name (`gmail`, `notifications` and the owner's `mcp-key` hash; at most 1 MiB, the runtime role may update only `content` and `updated_utc`). `security.mcp_idempotency` holds the MCP create results for 24 hours (one row for each user and key, result at most 1 MiB, the runtime role may update only `result`). Nothing is converted from the old files, so the first sign-in after the upgrade starts with empty documents ([upgrade steps](../../operations/README.md#maintenance-incidents-and-removal)). `tests/native.sh` checks the grants and undoes and reapplies the migration in its upgrade fixture. Settings archives carry the mail settings of the `gmail` document and nothing else from these tables.

## Activity changes

The [Security migration](../../../dotnet/DayByDay.Security.Common.Persistence/Migrations/20261218204741_ActivityChanges.cs) adds nullable `changes_json` to `security.activity`. Existing entries keep their original values and have no comparison. Follow the [normal update](../../operations/README.md#daily-operation) so the permissions service also grants the runtime role column-level update access when finishing an MCP call. The [native drill](../../../tests/native.sh) checks the previous schema, existing rows and grants. Take an export before updating. Rolling back the column alone discards the comparisons.

## Settings backup privileges

The [Settings restore](../../operations/recovery.md#restore-from-settings) uses both EF models. The [permission step](../../../devops/local/docker/permissions.sql) grants the runtime role `DELETE` on `security.activity`. Knowledge already permits deletion on its three tables. The runtime role cannot truncate tables or delete migration records. A browser restore leaves EF histories and the format markers intact.

## Upgrade and recovery guarantees

1. [PostgreSQL initialization](../../../devops/local/docker/postgres.sh) creates the database and [roles](../../../devops/local/docker/roles.sql). The two roles, `migrator` and `dayapp`, sign in with SCRAM-SHA-256 passwords (`POSTGRES_APP_PASSWORD` and `POSTGRES_MIGRATOR_PASSWORD` for the service, `PGPASSWORD` for the clients) over TCP on the internal `database` Docker network, which has no route out and no published port. The [pg_hba file](../../../devops/local/docker/pg_hba.conf) rejects everything else, and the `postgres` superuser is reachable only through the container's own Unix socket. The passwords are applied at every start, so a new one in the environment replaces the old one. The [Compose migrator](../../../devops/local/docker/compose.yml) and the application read the connection from the standard `PG*` variables.
2. The [migration runner](../../../dotnet/DayByDay.Tools.Migration/Runners/DatabaseMigrationRunner.cs) uses a shared connection, transaction and advisory lock. The [catalogue context](../../../dotnet/DayByDay.Tools.Migration/Runners/SchemaCatalogDbContext.cs) checks which schemas exist. A fresh database applies the Security and Knowledge histories in that order. Only current format 2 installations with complete, known history prefixes may upgrade. Model drift, missing markers and unknown versions stop migration. The runner verifies both active histories and markers before committing.
3. After EF commits, the separate `permissions` service grants runtime access to the current tables and revokes access to the retired schema and its tables, if present. The host's `--migrate` mode alone skips this step. Production startup performs no DDL.
4. An earlier format 2 installation or dump can include the retired `automation` schema. The upgrade leaves those records intact. If the database has Security and the retired schema but lacks Knowledge, the migration runner adds Knowledge within the same transaction. This case is indistinguishable from a pre-Questions database. Security alone is an incomplete installation and stops migration. Preserve an export before upgrading. The [native drill](../../../tests/native.sh) checks fresh installations, legacy upgrades, revocation of old grants and rejection of a partial restore.
5. Database format 1 used encrypted storage. The [recreation flow](../../operations/recovery.md#start-a-new-database) keeps those volumes offline. Earlier Planning and Operations migrations remain in the repository outside the active solution. The application deploys neither schema. Database formats are independent of [Settings archive versions](../../operations/recovery.md#restore-from-settings).
