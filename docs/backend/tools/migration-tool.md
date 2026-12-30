# Schemas and migrations

One PostgreSQL database holds four schemas. Each has its own EF Core context and history. The application never changes a schema when it starts.

| Module   | Context                                                                                                  | Migrations                                                                  |
| -------- | -------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------- |
| Security | [SecurityDbContext](../../../dotnet/DayByDay.Security.Common.Persistence/DbContext/SecurityDbContext.cs) | [Security](../../../dotnet/DayByDay.Security.Common.Persistence/Migrations) |
| Memory   | [MemoryDbContext](../../../dotnet/DayByDay.Memory.Common.Persistence/DbContext/MemoryDbContext.cs)       | [Memory](../../../dotnet/DayByDay.Memory.Common.Persistence/Migrations)     |
| Planning | [PlanningDbContext](../../../dotnet/DayByDay.Planning.Common.Persistence/DbContext/PlanningDbContext.cs) | [Planning](../../../dotnet/DayByDay.Planning.Common.Persistence/Migrations) |
| Messages | [MessagesDbContext](../../../dotnet/DayByDay.Messages.Common.Persistence/DbContext/MessagesDbContext.cs) | [Messages](../../../dotnet/DayByDay.Messages.Common.Persistence/Migrations) |

Each history starts with one `Initial` migration. Databases from before it are not supported.

## Use the EF tool

Restore once with `dotnet tool restore` and `dotnet restore DayByDay.slnx --locked-mode`. The design commands need no database. `Module` is `Security` (the default), `Memory`, `Planning` or `Messages`.

| Command                               | Result                                                |
| ------------------------------------- | ----------------------------------------------------- |
| `./ef migrations-list [Module]`       | List the migrations in the source.                    |
| `./ef migrations-check [Module]`      | Fail when the model differs from its snapshot.        |
| `./ef migrations-script [Module]`     | Print the SQL for review. Never run it in production. |
| `./ef migrations-add [Module] <Name>` | Write a migration and refresh the snapshot.           |
| `./ef database-update`                | Run `./daybyday migrate` on the installation.         |

## Change a schema

1. Change the model. A table with user data needs a `user_id` column, the user filter and an entry in the module's eraser and, when people should keep it, in the backup archive. Text that the person's key protects [needs more](../../security/encryption.md#protect-another-text).
2. Run `./ef migrations-add <Module> <Name>` and review the migration, the designer and the snapshot together.
3. Give `dayapp` only what the app needs in [permissions.sql](../../../devops/local/docker/permissions.sql): read, insert, delete and the columns an edit changes. The .NET suite connects as `dayapp`, so a missing permission fails there.
4. Run `./ef migrations-check` for all four modules and `tests/native.sh`, which migrates an empty database twice and checks the grants.
5. Never edit a migration that was released.

## How it runs

`./daybyday up` runs the `migrate` service with the `migrator` role and then the `permissions` service. The [runner](../../../dotnet/DayByDay.Tools.Migration/Runners/DatabaseMigrationRunner.cs) applies all four histories in one transaction under an advisory lock, and stops on an unknown or partial history. The app then signs in as `dayapp`, which cannot change a schema.

### Modules that had another name

An older database, also a restored export, can have two modules under former names. The runner knows both, moves the history of their migrations and gives the connected assistants the new names of their permissions. It stops without a change when a module is there under both names, because something else made one of them.

The memory module and its schema were called Knowledge. Its first migrations still create that schema, and `MemorySchema` moves the tables and drops it. [FormerMemoryDbContext](../../../dotnet/DayByDay.Tools.Migration/Migrations/FormerMemoryDbContext.cs) does the rest.

Text messages were the module Sms with the schema `sms`, and the settings and the bell of email were two documents in Security. `MessagesModule` moves the tables with their rows. Then the runner does what needs more than a table:

- [MessagesTransfer](../../../dotnet/DayByDay.Tools.Migration/Migrations/MessagesTransfer.cs) turns the two documents and the choices of a phone into rows, compares what it read with what is there, and only then deletes the documents.
- [SchemaCensusDbContext](../../../dotnet/DayByDay.Tools.Migration/Migrations/SchemaCensusDbContext.cs) counts the rows of each person in each table, and the costs in each currency, before and after. A difference stops the update.
- Nothing is decrypted, because the tool has no installation key. Encrypted values keep their row and the name of their field, so the app opens them as before.

All of it is in the same transaction, so an update that stops leaves the database as it was. [Update to Messages](../../operations/update-to-messages.md) says what people notice.
