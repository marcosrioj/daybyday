using System.Data;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Operations.Business.Backup.Persistence;

internal sealed class BackupDatabase(
    KnowledgeDbContext knowledge,
    BackupFiles files,
    BackupConfiguration configuration,
    TimeProvider clock
)
{
    public async Task<Guid> Create(CancellationToken ct)
    {
        var settings = await configuration.Capture(ct);
        await using var tx = await knowledge.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            ct
        );
        var snapshot = await Capture(tx, settings, ct);
        await tx.CommitAsync(ct);
        return await files.Save(snapshot, BackupArchive.Encode(snapshot), "manual", ct);
    }

    public async Task<Guid> Restore(BackupSnapshot snapshot, CancellationToken ct)
    {
        var (current, readError) = await configuration.TryCapture(ct);
        // The host gate excludes API calls. Share the question write lock through the safety
        // snapshot and replacement so tag associations stay consistent.
        await using var tx = await knowledge.Database.BeginTransactionAsync(ct);
        await knowledge.AcquireLock(7443003, ct);
        var before = await Capture(tx, current, ct);
        var safetyId = await files.Save(before, BackupArchive.Encode(before), "safety", ct);

        // Never replace settings that could not be saved. Record-only archives remain usable.
        var target = snapshot.Settings;
        if (target != null && readError != null)
        {
            throw readError;
        }

        await using var security = await JoinSecurity(tx, ct);

        await security.Activity.Where(row => row.InteractionId != null).ExecuteDeleteAsync(ct);
        await security.Activity.ExecuteDeleteAsync(ct);
        await knowledge.QuestionTags.ExecuteDeleteAsync(ct);
        await knowledge.Questions.ExecuteDeleteAsync(ct);
        await knowledge.Tags.ExecuteDeleteAsync(ct);

        await Insert(knowledge, snapshot.Questions, ct);
        await Insert(knowledge, snapshot.Tags, ct);
        await Insert(knowledge, snapshot.QuestionTags, ct);
        await Insert(security, snapshot.Activity.Where(row => row.InteractionId == null), ct);
        await Insert(security, snapshot.Activity.Where(row => row.InteractionId != null), ct);

        // Files are outside the transaction. Minimize the time between applying settings and committing.
        try
        {
            if (target != null && current != null)
            {
                await configuration.Apply(target, current, ct);
            }
            await tx.CommitAsync(ct);
        }
        catch when (target != null && current != null)
        {
            if (!await configuration.TryRevert(current, target))
            {
                Console.Error.WriteLine("Backup recovery incomplete. Check Mail and OpenAI settings.");
            }
            throw;
        }
        return safetyId;
    }

    private async Task<BackupSnapshot> Capture(
        IDbContextTransaction tx,
        BackupSettings? settings,
        CancellationToken ct
    )
    {
        await using var security = await JoinSecurity(tx, ct);
        var reader = new SnapshotReader();
        return new BackupSnapshot(
            clock.GetUtcNow(),
            await reader.Read(security.Activity, ct),
            await reader.Read(knowledge.Questions, ct),
            await reader.Read(knowledge.Tags, ct),
            await reader.Read(knowledge.QuestionTags, ct),
            settings
        );
    }

    // Both models share one physical connection and transaction.
    private async Task<SecurityDbContext> JoinSecurity(IDbContextTransaction tx, CancellationToken ct)
    {
        var context = ModuleDbContext.Create<SecurityDbContext>(knowledge.Database.GetDbConnection());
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
}
