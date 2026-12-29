using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.DbContext;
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
        await using var knowledge = ModuleDbContext.Create<KnowledgeDbContext>(connection);
        await using var planning = ModuleDbContext.Create<PlanningDbContext>(connection);
        await using var sms = ModuleDbContext.Create<SmsDbContext>(connection);
        await using var catalog = new SchemaCatalogDbContext(
            new DbContextOptionsBuilder<SchemaCatalogDbContext>().UseNpgsql(connection).Options
        );

        // Serialize concurrent deployments before inspecting schema history.
        await using var transaction = await security.Database.BeginTransactionAsync(ct);
        await security.AcquireLock(7443001, ct);
        await knowledge.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
        await planning.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
        await sms.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
        await catalog.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);

        // The first modules are installed together, so a database with only some of them is not one of ours to change. A
        // later module is added to a database that has all of those before it.
        ModuleDbContext[] first = [security, knowledge, planning];
        ModuleDbContext[] modules = [.. first, sms];
        var installed = await catalog.Inspect([.. modules.Select(context => context.Schema)], ct);
        if (installed.Count > 0 && !first.All(context => installed.Contains(context.Schema)))
        {
            throw new InvalidOperationException(
                "Incomplete database. Check the installation before migrating."
            );
        }

        foreach (var context in modules)
        {
            if (context.Database.HasPendingModelChanges())
            {
                throw new InvalidOperationException(
                    $"{context.Schema} has model changes without a migration."
                );
            }

            var known = context.Database.GetMigrations().ToArray();
            if (installed.Contains(context.Schema))
            {
                await VerifyVersion(context, ct);
                var applied = await History(context, ct);
                if (applied.Length == 0 || !applied.SequenceEqual(known.Take(applied.Length)))
                {
                    // Also a database of an earlier product version, which is not upgraded.
                    throw new InvalidOperationException($"Unsupported {context.Schema} migration history.");
                }
            }

            await context.Database.MigrateAsync(ct);
            await VerifyVersion(context, ct);
            if (!(await History(context, ct)).SequenceEqual(known))
            {
                throw new InvalidOperationException($"Incomplete {context.Schema} migration history.");
            }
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
