# ADR 001 · Local processing

A DayByDay installation serves one owner on one computer. The installation stores vault settings, routines and run history locally. Google Tasks and Google Calendar own current planning records.

```mermaid
flowchart TD
  Web[Web interface] -->|HTTPS| Host
  Client[Local MCP client] -->|HTTPS Bearer| Host
  Remote[Optional remote MCP client] -->|HTTPS| Cloudflare
  RemoteWeb[Remote browser] -->|HTTPS and Access| Cloudflare
  Cloudflare -->|Named tunnel| Connector[cloudflared in Compose]
  Connector -->|Private MCP on 8081| Host
  Connector -->|Access JWT on 8082| Host
  Host -->|OAuth| Google[Google Calendar and Tasks]
  Planning -->|HTTPS| Google
  Host --> MCP[DayByDay.Api.Mcp]
  MCP -->|authorize scope| Security
  MCP -->|feature services| Planning
  MCP -->|feature services| Automation
  Host --> Security
  Host --> Automation
  Security -->|VaultUnlockedNotification| Automation
  Automation -->|IGoogleTasksService| Planning
  Host --> Planning
  Host --> Operations
  Planning -->|Legacy records| EF[EF Core]
  Security --> EF
  Automation --> EF
  Operations --> EF
  Host -->|--migrate| Migration
  Migration --> EF
  Maintenance -->|recovery and key rotation| EF
  EF -->|Npgsql| PostgreSQL
  Permissions -->|grants and rotation function after migration| PostgreSQL
  PostgreSQL -->|dump| Backup
  Backup -->|age| Files
  CLI -->|temporary authorization| Providers
```

| Responsibility in Querify                          | DayByDay decision                                                                                                                                                                                                                                                                      |
| -------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Separate APIs and frontend                         | One host serves each allowed origin. The optional browser route requires a signed Access token. Node is required only for builds and tests.                                                                                                                                            |
| Identity and sessions                              | A local vault with one active session generation at a time. Signing in to a provider cannot unlock the vault.                                                                                                                                                                          |
| Broker, distributed cache and workers              | PostgreSQL outbox containing IDs, SignalR and BackgroundService. Clients tolerate duplicate notifications when they refresh queries.                                                                                                                                                   |
| Hangfire and dashboard                             | Cronos and short PostgreSQL transactions. The backup utility has an independent schedule.                                                                                                                                                                                              |
| Database per service                               | One database with four schemas. Grants isolate infrastructure roles. The application process uses the same `dayapp` role across modules.                                                                                                                                               |
| External storage and logs                          | Encrypted backups and signed manifests on a bind mount, minimal local diagnostics and no automatic uploads.                                                                                                                                                                            |
| Tenant identity, billing and public administration | A single-owner installation requires none of these services.                                                                                                                                                                                                                           |
| Standalone MCP server                              | The host serves an [MCP adapter](../../dotnet/DayByDay.Api.Mcp) locally and optionally through a dedicated [Cloudflare Tunnel](../integrations/cloudflare-tunnel.md). Both paths check a scoped Bearer key while the vault is unlocked and dispatch through existing feature services. |

## Backend organization

The [solution](../../DayByDay.slnx) adapts Querify's nested folders to one local application. The single web host lives under `Api`. Each module groups features under `Business` and its domain and persistence projects under `Common`. The Watchdog lives under `Operations/Worker/Business`. Shared contracts live under `Models`, EF Core support under `Common/EntityFramework/Core` and shared infrastructure under `Common/Infrastructure`. The `Tools` folder groups migration, maintenance and provider integrations.

Project directories under `dotnet/` and `tests/`, project filenames, assemblies and root namespaces follow the solution folder order. For example, `Api` contains `DayByDay.Api.Host` and `DayByDay.Api.Mcp`. The folder `Security/Common/Domain` contains `DayByDay.Security.Common.Domain`. Feature names follow the module and `Business` segments directly.

The [backend patterns guide](../backend/patterns.md) covers responsibilities across the host, features, contracts and persistence. The [reference map](reference-map.md) connects each decision to its sources and tests.

## Schema migrations

All .NET database access uses EF Core with Npgsql as the PostgreSQL provider. Planning, Security, Automation and Operations each own a context, model configurations, migrations and a snapshot in their `Common/Persistence` project. The shared [ModuleDbContext](../../dotnet/DayByDay.Common.EntityFramework.Core/DbContext/ModuleDbContext.cs) maps transaction locks and two tables with distinct purposes in each schema.

- `ef_migrations` records the EF migration IDs applied to that context.
- `migrations` retains the integer marker `version = 1` for backup and restore compatibility. Adding an index, for example, can advance EF history without changing the backup format.

The host's `--migrate` entry point calls `DatabaseMigrationRunner` in [DayByDay.Tools.Migration](../../dotnet/DayByDay.Tools.Migration) with the restricted `migrator` role. The runner coordinates all four contexts in one transaction under a PostgreSQL advisory lock. For an original version 1 installation, it checks the catalogue against the initial EF migrations and records their IDs. Pending migrations preserve planning data and revoke the original single-purpose grant. Only new vault creation issues the [initial MCP key](../integrations/mcp.md#first-vault-key). Incomplete version markers, unknown histories or a failure in any module prevent the transaction from committing.

Use the [migration tool guide](../backend/tools/migration-tool.md) for offline work on one context and installation updates across all four. PostgreSQL [roles](../../devops/local/docker/roles.sql) are created during database initialization. After the EF transaction commits, the installer runs the separate `permissions` service to apply [grants and the exclusive lock function](../../devops/local/docker/permissions.sql) for offline key rotation. `DayByDay.Tools.Maintenance` handles recovery and key rotation.

## Scheduling

`Querify.Common.Infrastructure.Hangfire` references Hangfire.Core 1.8.23 and Hangfire.PostgreSql 1.21.1. The review checked local licence metadata (LGPL v3 as an option for Core and LGPL v3 for storage) and the storage package's declared Npgsql 6.0.11 dependency. This combination remains untested on .NET 11. [Argument serialization](https://docs.hangfire.io/en/latest/background-methods/passing-arguments.html), separate job storage and the risk of two schedulers would require additional data protection rules. DayByDay uses one table for occurrences and short PostgreSQL transactions for local effects. [Cronos](https://github.com/HangfireIO/Cronos) only calculates scheduled instants. Tests cover time zone transitions.

The [Automation transaction](../../dotnet/DayByDay.Automation.Common.Persistence/Transactions/AutomationTransaction.cs) acquires a PostgreSQL advisory lock through EF Core. The scheduler processes one run at a time. A unique constraint on the routine and scheduled instant prevents duplicate occurrences. Version and status checks guard routine updates and run transitions. Production routines read Google Tasks and store aggregate summaries in Automation. They do not edit tasks. Only the disposable fixture uses local task changes.

The [processor](../../dotnet/DayByDay.Automation.Business.Run/Commands/ProcessDueRuns) creates a savepoint after queuing due occurrences. If execution fails, it rolls back the attempted effects and records the failure, or returns the run to `waiting_for_unlock` if the vault has locked. A crash or connection loss before commit rolls back the entire transaction and releases the lock.

This mechanism provides no distributed lease or guarantees for external calls. No provider participates in the transaction. Automated external writes would require a renewable reservation, a generation identifier, a limit, a receipt and reconciliation.

```mermaid
stateDiagram-v2
    state Pending {
        [*] --> queued : vault unlocked
        [*] --> waiting_for_unlock : vault locked
        queued --> waiting_for_unlock : vault locks
    }
    [*] --> Pending
    Pending --> cancelled
    Pending --> failed
    Pending --> completed : summary recorded
```

After unlock, the scheduler can select either pending status directly. It does not need to rewrite a waiting run to `queued` first.
