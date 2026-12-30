using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Erasure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.PurgeMessages;

// Conversations, messages and phones that are no longer connected go after the days that an admin set, and so do the people
// who never agreed to messages once no conversation with them is left. A mailbox keeps its email. A record of consent stays as
// long as the account, because it proves why a message was allowed.
internal sealed class PurgeMessagesCommandHandler(
    MessageStore store,
    SmsPolicy policy,
    EmailParcels parcels,
    TimeProvider clock
) : IRequestHandler<PurgeMessagesCommand, bool>
{
    private const int Batch = 200;

    public async Task<bool> Handle(PurgeMessagesCommand command, CancellationToken ct)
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
            && row.Address != ""
            && !db.Conversations.Any(thread => thread.ParticipantId == row.Id)
            && !db.Members.Any(member => member.ParticipantId == row.Id)
        );
        var lines = db.Notifications.Where(row => row.CreatedUtc < before);
        var imports = db.Imports.Where(row => row.FinishedUtc < before);
        var idle = People.Idle(db, db.Participants, before);
        if (
            messages.Length + threads.Length == 0
            && !await receipts.AnyAsync(ct)
            && !await verifications.AnyAsync(ct)
            && !await phones.AnyAsync(ct)
            && !await removed.AnyAsync(ct)
            && !await idle.AnyAsync(ct)
            && !await lines.AnyAsync(ct)
            && !await imports.AnyAsync(ct)
        )
        {
            return false;
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var files = await MessageRows.Delete(db, messages, ct);
        // A conversation whose messages did not all fit goes with the next run.
        await db
            .Conversations.Where(row =>
                threads.Contains(row.Id) && !db.Messages.Any(item => item.ConversationId == row.Id)
            )
            .ExecuteDeleteAsync(ct);
        await receipts.ExecuteDeleteAsync(ct);
        await lines.ExecuteDeleteAsync(ct);
        await imports.ExecuteDeleteAsync(ct);
        await verifications.ExecuteDeleteAsync(ct);
        await phones.ExecuteDeleteAsync(ct);
        await removed.ExecuteUpdateAsync(
            set => set.SetProperty(row => row.Name, "").SetProperty(row => row.Address, ""),
            ct
        );
        await People.Retire(idle, now, ct);
        await transaction.CommitAsync(ct);
        foreach (var file in files)
        {
            await parcels.Forget(file);
        }
        return true;
    }
}
