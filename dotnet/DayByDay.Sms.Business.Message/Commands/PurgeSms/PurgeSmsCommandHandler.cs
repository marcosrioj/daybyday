using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.PurgeSms;

// Conversations, messages and phones that are no longer connected go after the days that an admin set, and so do the people
// who never agreed to messages once no conversation with them is left. A record of consent stays as long as the account,
// because it proves why a message was allowed.
internal sealed class PurgeSmsCommandHandler(SmsStore store, SmsPolicy policy, TimeProvider clock)
    : IRequestHandler<PurgeSmsCommand, bool>
{
    private const int Batch = 200;

    public async Task<bool> Handle(PurgeSmsCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var before = now - policy.Keep;
        await using var db = await store.Open(ct);
        var threads = await db
            .Conversations.Where(row => row.UpdatedUtc < before)
            .OrderBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(Batch)
            .ToArrayAsync(ct);
        var messages = await db
            .Messages.Where(row =>
                (row.ConversationId != null && threads.Contains(row.ConversationId.Value))
                || (row.ConversationId == null && row.UpdatedUtc < before)
            )
            .OrderBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(Batch * 10)
            .ToArrayAsync(ct);
        var receipts = db.Receipts.Where(row => row.CreatedUtc < before && row.FinishedUtc != null);
        // Also a number that somebody typed and never proved.
        var verifications = db.Verifications.Where(row => row.CreatedUtc < before);
        var phones = db.Phones.Where(row => row.RevokedUtc < before);
        // A person who was removed keeps no name and no number here. The records of their consent hold neither.
        var removed = db.Participants.Where(row =>
            row.RemovedUtc < before
            && row.Number != ""
            && !db.Conversations.Any(thread => thread.ParticipantId == row.Id)
        );
        var idle = SmsPeople.Idle(db, db.Participants, before);
        if (
            messages.Length + threads.Length == 0
            && !await receipts.AnyAsync(ct)
            && !await verifications.AnyAsync(ct)
            && !await phones.AnyAsync(ct)
            && !await removed.AnyAsync(ct)
            && !await idle.AnyAsync(ct)
        )
        {
            return false;
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        await Delete(db, messages, ct);
        // A conversation whose messages did not all fit goes with the next run.
        await db
            .Conversations.Where(row =>
                threads.Contains(row.Id) && !db.Messages.Any(item => item.ConversationId == row.Id)
            )
            .ExecuteDeleteAsync(ct);
        await receipts.ExecuteDeleteAsync(ct);
        await verifications.ExecuteDeleteAsync(ct);
        await phones.ExecuteDeleteAsync(ct);
        await removed.ExecuteUpdateAsync(
            set => set.SetProperty(row => row.Name, "").SetProperty(row => row.Number, ""),
            ct
        );
        await idle.ExecuteUpdateAsync(
            set =>
                set.SetProperty(row => row.RemovedUtc, now)
                    .SetProperty(row => row.Name, "")
                    .SetProperty(row => row.Number, "")
                    .SetProperty(row => row.Version, row => row.Version + 1)
                    .SetProperty(row => row.UpdatedUtc, now),
            ct
        );
        await transaction.CommitAsync(ct);
        return true;
    }

    private static async Task Delete(SmsDbContext db, Guid[] messages, CancellationToken ct)
    {
        foreach (var part in messages.Chunk(500))
        {
            await db
                .Transitions.Where(row =>
                    db.Attempts.Any(attempt =>
                        attempt.Id == row.AttemptId && part.Contains(attempt.DispatchId)
                    )
                )
                .ExecuteDeleteAsync(ct);
            await db.Attempts.Where(row => part.Contains(row.DispatchId)).ExecuteDeleteAsync(ct);
            await db.Dispatches.Where(row => part.Contains(row.Id)).ExecuteDeleteAsync(ct);
            await db.Messages.Where(row => part.Contains(row.Id)).ExecuteDeleteAsync(ct);
        }
    }
}
