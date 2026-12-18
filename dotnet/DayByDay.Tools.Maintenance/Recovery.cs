using System.Security.Cryptography;
using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Tools.Maintenance;

internal static class Recovery
{
    public static async Task VerifyKit(MaintenanceContexts db, Machine? replacement, CancellationToken ct)
    {
        var original = await db.ReadOwner(ct);
        var envelope = Envelope.ReadOffline(original);
        var key = Convert.FromBase64String(Console.ReadLine()!);
        byte[] dek;
        try
        {
            dek = envelope.Recover(key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        try
        {
            var items = await Verify(ProtectedRecords.Items(db.Planning, ct), dek);
            Console.WriteLine($"items verified {items}");
            var history = await Verify(ProtectedRecords.History(db.Planning, ct), dek);
            Console.WriteLine($"history verified {history}");
            await CheckAutomation(db.Automation, dek, replacement, ct);
            if (replacement != null)
            {
                var updated = (await envelope.Wrap(Console.ReadLine()!, 5, dek)) with { Factor = null };
                await db.ReplaceOwner(original, replacement.SignOwner(updated), ct);
                await db.Planning.Outbox.ExecuteDeleteAsync(ct);
                await db.Operations.Locks.ExecuteDeleteAsync(ct);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
        }
    }

    private static async Task<long> Verify(IAsyncEnumerable<ProtectedRecords.Row> rows, byte[] dek)
    {
        long count = 0;
        await foreach (var row in rows)
        {
            var plain = Crypto.Open(dek, row.Context, row.Value);
            CryptographicOperations.ZeroMemory(plain);
            count++;
        }
        return count;
    }

    private static async Task CheckAutomation(
        AutomationDbContext db,
        byte[] dek,
        Machine? replacement,
        CancellationToken ct
    )
    {
        using var vault = new Vault(TimeProvider.System);
        vault.Start(dek, 60);
        List<RoutineSnapshot> definitions = [];
        await foreach (var row in ProtectedRecords.Snapshots(db, ct))
        {
            var routine = vault.Decrypt<RoutineSnapshot>(row.Context, row.Value);
            if (
                routine.Id != row.Id
                || routine.Version != row.Version
                || definitions.Count >= RoutineRules.MaximumCount
            )
            {
                throw new CryptographicException();
            }

            definitions.Add(routine);
        }
        await Verify(ProtectedRecords.Results(db, ct), dek);
        if (replacement == null)
        {
            return;
        }

        foreach (var routine in definitions)
        {
            var name = vault.Encrypt($"name/{routine.Id}/{routine.Version}", routine.Name);
            var schedule = new Schedule(
                routine.Id,
                routine.Version,
                routine.Kind,
                name,
                routine.Cron,
                routine.Zone,
                true,
                DateTimeOffset.UnixEpoch
            );
            var definition = replacement.Protect($"schedule/{routine.Id}/{routine.Version}", schedule);
            var changed = await db
                .Routines.Where(row => row.Id == routine.Id && row.Version == routine.Version)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Definition, definition), ct);
            if (changed != 1)
            {
                throw ApiErrorException.Conflict;
            }
        }

        // Keep historical results, destroy outstanding capabilities and require new requests.
        await db.Runs.ExecuteUpdateAsync(
            set =>
                set.SetProperty(run => run.Ticket, Array.Empty<byte>())
                    .SetProperty(
                        run => run.Status,
                        run =>
                            run.Status == "failed"
                            || run.Status == "cancelled"
                            || run.Status == "rejected"
                            || run.Status == "completed"
                                ? run.Status
                                : "cancelled"
                    )
                    .SetProperty(run => run.FinishedUtc, run => run.FinishedUtc ?? DateTimeOffset.UtcNow),
            ct
        );
    }
}
