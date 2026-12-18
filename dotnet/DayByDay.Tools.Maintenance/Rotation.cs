using System.Security.Cryptography;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Tools.Maintenance;

// Runs only inside Maintenance's advisory lock and single transaction. The CLI
// has already tested this exact backup against a disposable database.
internal static class Rotation
{
    public static async Task Run(MaintenanceContexts db, Machine machine, CancellationToken ct)
    {
        var backup = Guid.ParseExact(Console.ReadLine()!, "D");
        var phrase = Console.ReadLine()!;
        await db.Security.RequireOfflineRotation(ct);
        await RequireFreshBackup(db, backup, ct);

        var original = await db.ReadOwner(ct);
        var owner = machine.Owner(original);
        var current = await owner.Unlock(phrase);
        byte[] next = [];
        byte[] recovery = [];
        try
        {
            next = RandomNumberGenerator.GetBytes(32);
            recovery = Convert.FromBase64String(Console.ReadLine()!);
            Verify(owner, current, recovery);
            var rotated = await owner.Wrap(phrase, owner.Idle, next);
            rotated = rotated with
            {
                Proof = Crypto.Seal(next, "sentinel", "DayByDay"u8),
                Recovery = Crypto.Seal(recovery, "kit", next),
            };
            Verify(rotated, next, recovery);
            await RewritePlanning(db.Planning, current, next, ct);
            await RewriteAutomation(db.Automation, machine, current, next, ct);
            await db.ReplaceOwner(original, machine.SignOwner(rotated), ct);
            db.Security.Audit.Add(
                new()
                {
                    Scope = "rotate-key",
                    Outcome = "ok",
                    Correlation = backup,
                }
            );
            await db.Security.SaveChangesAsync(ct);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(current);
            CryptographicOperations.ZeroMemory(next);
            CryptographicOperations.ZeroMemory(recovery);
        }
    }

    private static async Task RequireFreshBackup(MaintenanceContexts db, Guid backup, CancellationToken ct)
    {
        // Both bounds use PostgreSQL transaction time through the EF provider.
        var fresh = await db
            .Operations.Backups.AsNoTracking()
            .AnyAsync(
                row =>
                    row.Id == backup
                    && row.Status == "completed"
                    && row.SizeBytes > 128
                    && row.CompletedUtc >= DateTimeOffset.UtcNow.AddMinutes(-30)
                    && row.CompletedUtc <= DateTimeOffset.UtcNow,
                ct
            );
        if (
            !fresh
            || await db
                .Security.Audit.AsNoTracking()
                .AnyAsync(row => row.Correlation == backup && row.Scope == "rotate-key", ct)
        )
        {
            throw ApiErrorException.Denied;
        }
    }

    private static void Verify(Envelope envelope, byte[] expected, byte[] recovery)
    {
        var opened = envelope.Recover(recovery);
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(expected, opened))
            {
                throw ApiErrorException.Denied;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(opened);
        }
    }

    private static byte[] Replace(byte[] from, byte[] to, string context, byte[] ciphertext)
    {
        var clear = Crypto.Open(from, context, ciphertext);
        try
        {
            return Crypto.Seal(to, context, clear);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }

    private static async Task RewritePlanning(
        PlanningDbContext db,
        byte[] from,
        byte[] to,
        CancellationToken ct
    )
    {
        // Re-encryption leaves the business revision unchanged and must not emit history or outbox events.
        await foreach (var row in ProtectedRecords.Items(db, ct))
        {
            var value = Replace(from, to, row.Context, row.Value);
            RequireSingle(
                await db
                    .Items.Where(item => item.Id == row.Id && item.Version == row.Version)
                    .ExecuteUpdateAsync(set => set.SetProperty(item => item.Payload, value), ct)
            );
        }
        await foreach (var row in ProtectedRecords.History(db, ct))
        {
            var value = Replace(from, to, row.Context, row.Value);
            RequireSingle(
                await db
                    .History.Where(item => item.Id == row.Id && item.Version == row.Version)
                    .ExecuteUpdateAsync(set => set.SetProperty(item => item.Payload, value), ct)
            );
        }
    }

    private static async Task RewriteAutomation(
        AutomationDbContext db,
        Machine machine,
        byte[] from,
        byte[] to,
        CancellationToken ct
    )
    {
        await foreach (var row in ProtectedRecords.Schedules(db, ct))
        {
            var schedule = machine.Verify<Schedule>(row.Context, row.Value);
            if (schedule.Id != row.Id || schedule.Version != row.Version)
            {
                throw ApiErrorException.Conflict;
            }

            var name = Replace(from, to, $"name/{row.Id}/{row.Version}", schedule.Name);
            var value = machine.Protect(row.Context, schedule with { Name = name });
            RequireSingle(
                await db
                    .Routines.Where(routine => routine.Id == row.Id && routine.Version == row.Version)
                    .ExecuteUpdateAsync(set => set.SetProperty(routine => routine.Definition, value), ct)
            );
        }
        await foreach (var row in ProtectedRecords.Snapshots(db, ct))
        {
            var value = Replace(from, to, row.Context, row.Value);
            RequireSingle(
                await db
                    .Routines.Where(routine => routine.Id == row.Id && routine.Version == row.Version)
                    .ExecuteUpdateAsync(set => set.SetProperty(routine => routine.Snapshot, value), ct)
            );
        }
        await foreach (var row in ProtectedRecords.Results(db, ct))
        {
            var value = Replace(from, to, row.Context, row.Value);
            RequireSingle(
                await db
                    .Runs.Where(run => run.Id == row.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(run => run.Result, value), ct)
            );
        }
    }

    private static void RequireSingle(int changed)
    {
        if (changed != 1)
        {
            throw ApiErrorException.Conflict;
        }
    }
}
