using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace DayByDay.Tools.Maintenance;

public static class Maintenance
{
    public static async Task Run(
        string operation,
        NpgsqlDataSource db,
        Machine machine,
        CancellationToken ct = default
    )
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var security = ModuleDbContext.Create<SecurityDbContext>(connection);
        await using var transaction = await security.Database.BeginTransactionAsync(ct);
        await security.AcquireLock(7443001, ct);

        await using var planning = ModuleDbContext.Create<PlanningDbContext>(connection);
        await using var automation = ModuleDbContext.Create<AutomationDbContext>(connection);
        await using var operations = ModuleDbContext.Create<OperationsDbContext>(connection);
        var shared = transaction.GetDbTransaction();
        await planning.Database.UseTransactionAsync(shared, ct);
        await automation.Database.UseTransactionAsync(shared, ct);
        await operations.Database.UseTransactionAsync(shared, ct);
        var contexts = new MaintenanceContexts(security, planning, automation, operations);

        switch (operation)
        {
            case "--rotate-key":
                await Rotation.Run(contexts, machine, ct);
                break;
            case "--verify-kit":
            case "--recover-kit":
                await Recovery.VerifyKit(contexts, operation == "--recover-kit" ? machine : null, ct);
                break;
            default:
                throw new ArgumentException();
        }
        await transaction.CommitAsync(ct);
        Console.WriteLine("OK");
    }
}

internal sealed record MaintenanceContexts(
    SecurityDbContext Security,
    PlanningDbContext Planning,
    AutomationDbContext Automation,
    OperationsDbContext Operations
)
{
    public async Task<byte[]> ReadOwner(CancellationToken ct) =>
        await Security.Owners.AsNoTracking().Select(owner => owner.Envelope).SingleOrDefaultAsync(ct)
        ?? throw ApiErrorException.Denied;

    public async Task ReplaceOwner(byte[] original, byte[] replacement, CancellationToken ct)
    {
        var changed = await Security
            .Owners.Where(owner => owner.Envelope == original)
            .ExecuteUpdateAsync(set => set.SetProperty(owner => owner.Envelope, replacement), ct);
        if (changed != 1)
        {
            throw ApiErrorException.Conflict;
        }

        await Security.McpGrants.ExecuteDeleteAsync(ct);
    }
}
