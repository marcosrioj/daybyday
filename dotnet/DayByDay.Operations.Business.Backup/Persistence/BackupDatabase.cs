using System.Data;
using System.Text.Json;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Operations.Business.Backup.Persistence;

internal sealed class BackupDatabase(AutomationDbContext automation, BackupFiles files, TimeProvider clock)
{
    public async Task<Guid> Create(CancellationToken ct)
    {
        await using var tx = await automation.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            ct
        );
        var snapshot = await Capture(tx, ct);
        await tx.CommitAsync(ct);
        return await files.Save(snapshot, BackupArchive.Encode(snapshot), "manual", ct);
    }

    public async Task<Guid> Restore(BackupSnapshot snapshot, CancellationToken ct)
    {
        // The host gate excludes API calls. Wait for any scheduler transaction to finish before
        // taking the safety copy, then hold its lock through the replacement and commit.
        await using var tx = await automation.Database.BeginTransactionAsync(ct);
        await automation.AcquireLock(7443002, ct);
        await automation.AcquireLock(7443003, ct);
        var before = await Capture(tx, ct);
        var safetyId = await files.Save(before, BackupArchive.Encode(before), "safety", ct);

        await using var security = await Join<SecurityDbContext>(tx, ct);
        await using var knowledge = await Join<KnowledgeDbContext>(tx, ct);

        await security.Activity.Where(row => row.InteractionId != null).ExecuteDeleteAsync(ct);
        await security.Activity.ExecuteDeleteAsync(ct);
        await knowledge.QuestionTags.ExecuteDeleteAsync(ct);
        await knowledge.Questions.ExecuteDeleteAsync(ct);
        await knowledge.Tags.ExecuteDeleteAsync(ct);
        await automation.Runs.ExecuteDeleteAsync(ct);
        await automation.Routines.ExecuteDeleteAsync(ct);

        PauseAutomation(snapshot, clock.GetUtcNow());
        await Insert(automation, snapshot.Routines, ct);
        await Insert(automation, snapshot.Runs, ct);
        await Insert(knowledge, snapshot.Questions, ct);
        await Insert(knowledge, snapshot.Tags, ct);
        await Insert(knowledge, snapshot.QuestionTags, ct);
        await Insert(security, snapshot.Activity.Where(row => row.InteractionId == null), ct);
        await Insert(security, snapshot.Activity.Where(row => row.InteractionId != null), ct);
        await tx.CommitAsync(ct);
        return safetyId;
    }

    private async Task<BackupSnapshot> Capture(IDbContextTransaction tx, CancellationToken ct)
    {
        await using var security = await Join<SecurityDbContext>(tx, ct);
        await using var knowledge = await Join<KnowledgeDbContext>(tx, ct);
        var reader = new SnapshotReader();
        return new BackupSnapshot(
            clock.GetUtcNow(),
            await reader.Read(automation.Routines, ct),
            await reader.Read(automation.Runs, ct),
            await reader.Read(security.Activity, ct),
            await reader.Read(knowledge.Questions, ct),
            await reader.Read(knowledge.Tags, ct),
            await reader.Read(knowledge.QuestionTags, ct)
        );
    }

    // The three owning models share one physical connection and transaction.
    private async Task<T> Join<T>(IDbContextTransaction tx, CancellationToken ct)
        where T : ModuleDbContext, IModuleContext<T>
    {
        var context = ModuleDbContext.Create<T>(automation.Database.GetDbConnection());
        try
        {
            await context.Database.UseTransactionAsync(tx.GetDbTransaction(), ct);
            return context;
        }
        catch
        {
            await context.DisposeAsync();
            throw;
        }
    }

    private static async Task Insert<T>(ModuleDbContext db, IEnumerable<T> entries, CancellationToken ct)
        where T : class
    {
        foreach (var batch in entries.Chunk(256))
        {
            db.Set<T>().AddRange(batch);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    internal static void PauseAutomation(BackupSnapshot snapshot, DateTimeOffset now)
    {
        foreach (var row in snapshot.Routines)
        {
            var schedule = JsonSerializer.Deserialize<RoutineDefinition>(row.Definition)!;
            if (!schedule.Paused)
            {
                row.Definition = JsonSerializer.Serialize(schedule with { Paused = true });
            }
        }
        foreach (var run in snapshot.Runs.Where(row => row.Status == "queued"))
        {
            run.Status = "cancelled";
            run.FinishedUtc = now;
        }
    }
}
