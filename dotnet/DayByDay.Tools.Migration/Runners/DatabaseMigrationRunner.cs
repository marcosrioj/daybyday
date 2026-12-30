using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Tools.Migration.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace DayByDay.Tools.Migration.Runners;

public static class DatabaseMigrationRunner
{
    public static async Task Update(NpgsqlDataSource db, CancellationToken ct = default)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var security = ModuleDbContext.Create<SecurityDbContext>(connection);
        await using var memory = ModuleDbContext.Create<MemoryDbContext>(connection);
        await using var planning = ModuleDbContext.Create<PlanningDbContext>(connection);
        await using var messages = ModuleDbContext.Create<MessagesDbContext>(connection);
        await using var knowledge = ModuleDbContext.Create<FormerMemoryDbContext>(connection);
        await using var sms = ModuleDbContext.Create<FormerSmsDbContext>(connection);
        await using var census = new SchemaCensusDbContext(
            new DbContextOptionsBuilder<SchemaCensusDbContext>().UseNpgsql(connection).Options
        );
        await using var catalog = new SchemaCatalogDbContext(
            new DbContextOptionsBuilder<SchemaCatalogDbContext>().UseNpgsql(connection).Options
        );

        // Serialize concurrent deployments before inspecting schema history.
        await using var transaction = await security.Database.BeginTransactionAsync(ct);
        await security.AcquireLock(7443001, ct);
        foreach (
            var context in new DbContext[] { memory, planning, messages, knowledge, sms, census, catalog }
        )
        {
            await context.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
        }

        // The first modules are installed together, so a database with only some of them is not one of ours to change. A
        // later module is added to a database that has all of those before it.
        ModuleDbContext[] first = [security, memory, planning];
        ModuleDbContext[] modules = [.. first, messages];
        FormerDbContext[] formers = [knowledge, sms];
        var installed = await catalog.Inspect(
            [.. modules.Select(context => context.Schema), .. formers.Select(context => context.Schema)],
            ct
        );
        // Both at once means that something else made one of them. Going on would leave the rows of the former one behind.
        if (
            installed.IsSupersetOf([knowledge.Schema, memory.Schema])
            || installed.IsSupersetOf([sms.Schema, messages.Schema])
        )
        {
            throw new InvalidOperationException(
                "A module is in the database under its former name and under its present one. Nothing was changed."
            );
        }
        // Where a module is before its migrations run: under its own name, or under the one it had before.
        ModuleDbContext Current(ModuleDbContext context)
        {
            FormerDbContext? former =
                context == memory ? knowledge
                : context == messages ? sms
                : null;
            return former != null && installed.Contains(former.Schema) && !installed.Contains(context.Schema)
                ? former
                : context;
        }
        if (installed.Count > 0 && !first.All(context => installed.Contains(Current(context).Schema)))
        {
            throw new InvalidOperationException(
                "Incomplete database. Check the installation before migrating."
            );
        }
        // Messages of all channels are one module since December 30, 2026. A database from before then has what belongs to it
        // in other places, also when it never had text messages.
        var transfer = installed.Count > 0 && !installed.Contains(messages.Schema);
        FormerSmsDbContext.Choice[] choices = [];
        string[] counted = [];

        foreach (var context in modules)
        {
            if (context.Database.HasPendingModelChanges())
            {
                throw new InvalidOperationException(
                    $"{context.Schema} has model changes without a migration."
                );
            }

            var known = context.Database.GetMigrations().ToArray();
            var current = Current(context);
            if (installed.Contains(current.Schema))
            {
                await VerifyVersion(current, ct);
                var applied = await History(current, ct);
                if (applied.Length == 0 || !applied.SequenceEqual(known.Take(applied.Length)))
                {
                    // Also a database of an earlier product version, which is not upgraded.
                    throw new InvalidOperationException($"Unsupported {current.Schema} migration history.");
                }
                if (current is FormerDbContext former)
                {
                    await former.MoveHistory(context, ct);
                }
                if (current == sms)
                {
                    await messages.Database.MigrateAsync(FormerSmsDbContext.Last, ct);
                    choices = await sms.Choices(ct);
                    counted = await census.Count(SchemaCensusDbContext.Former, ct);
                }
            }

            await context.Database.MigrateAsync(ct);
            await VerifyVersion(context, ct);
            if (!(await History(context, ct)).SequenceEqual(known))
            {
                throw new InvalidOperationException($"Incomplete {context.Schema} migration history.");
            }
        }

        if (Current(memory) == knowledge)
        {
            await FormerMemoryDbContext.RenamePermissions(security, ct);
        }
        if (transfer)
        {
            var present = await census.Count(SchemaCensusDbContext.Present, ct);
            if (counted.Length > 0 && !counted.SequenceEqual(present))
            {
                throw new InvalidOperationException("Not every text message was moved. Nothing was changed.");
            }
            await FormerSmsDbContext.RenamePermissions(security, ct);
            await new MessagesTransfer(security, messages, TimeProvider.System.GetUtcNow()).Run(choices, ct);
        }
        await transaction.CommitAsync(ct);
        Console.WriteLine("Database migrations complete.");
    }

    private static Task<string[]> History(ModuleDbContext context, CancellationToken ct) =>
        context
            .MigrationHistory.AsNoTracking()
            .OrderBy(row => row.MigrationId)
            .Select(row => row.MigrationId)
            .ToArrayAsync(ct);

    private static async Task VerifyVersion(ModuleDbContext context, CancellationToken ct)
    {
        var versions = await context.SchemaVersions.Select(row => row.Version).Take(2).ToArrayAsync(ct);
        if (versions is not [2])
        {
            throw new InvalidOperationException($"Unsupported {context.Schema} database format.");
        }
    }
}
