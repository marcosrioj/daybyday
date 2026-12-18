using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Common.EntityFramework.Core.Entities;
using DayByDay.Operations.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace DayByDay.Tools.Migration.Runners;

public static class DatabaseMigrationRunner
{
    public static async Task Update(NpgsqlDataSource db, CancellationToken ct = default)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var security = ModuleDbContext.Create<SecurityDbContext>(connection);
        await using var automation = ModuleDbContext.Create<AutomationDbContext>(connection);
        await using var operations = ModuleDbContext.Create<OperationsDbContext>(connection);
        await using var planning = ModuleDbContext.Create<PlanningDbContext>(connection);
        await using var catalog = new SchemaCatalogDbContext(
            new DbContextOptionsBuilder<SchemaCatalogDbContext>().UseNpgsql(connection).Options
        );
        ModuleDbContext[] modules = [security, automation, operations, planning];

        // The offline key and recovery tools acquire the same transaction lock.
        await using var transaction = await security.Database.BeginTransactionAsync(ct);
        await security.AcquireLock(7443001, ct);
        foreach (var context in modules.Skip(1))
        {
            await context.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
        }

        await catalog.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);

        var state = await catalog.Inspect(modules.Select(context => context.Schema).ToArray(), ct);
        foreach (var context in modules)
        {
            if (context.Database.HasPendingModelChanges())
            {
                throw new InvalidOperationException(
                    $"{context.Schema} has model changes without a migration."
                );
            }

            var known = context.Database.GetMigrations().ToArray();
            if (state is not Installation.Empty)
            {
                await VerifyVersion(context, ct);
            }

            if (state is Installation.Legacy)
            {
                await Adopt(context, catalog, known.First(), ct);
            }

            if (state is Installation.Managed)
            {
                var applied = await History(context, ct);
                if (applied.Length == 0 || !applied.SequenceEqual(known.Take(applied.Length)))
                {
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
        if (versions is not [1])
        {
            throw new InvalidOperationException($"Unsupported {context.Schema} backup version.");
        }
    }

    private static async Task Adopt(
        ModuleDbContext context,
        SchemaCatalogDbContext catalog,
        string id,
        CancellationToken ct
    )
    {
        var assembly = context.GetService<IMigrationsAssembly>();
        var initial = assembly.CreateMigration(assembly.Migrations[id], context.Database.ProviderName!);
        await catalog.ValidateLegacy(context.Schema, initial.UpOperations, ct);

        await context.GetService<IHistoryRepository>().CreateIfNotExistsAsync(ct);
        context.MigrationHistory.Add(
            new MigrationEntry { MigrationId = id, ProductVersion = initial.TargetModel.GetProductVersion()! }
        );
        await context.SaveChangesAsync(ct);
    }
}
