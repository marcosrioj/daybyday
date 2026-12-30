using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Erasure;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ClearMailbox;

// Only the copies go. The mailbox is not touched, and neither are the tasks and events that its mail made. An account that is not
// connected any more leaves nothing behind, not even its address and the choices for it.
internal sealed class ClearMailboxCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    MessageOrders orders,
    EmailParcels parcels,
    EmailHistory history,
    TimeProvider clock
) : IRequestHandler<ClearMailboxCommand, bool>
{
    public async Task<bool> Handle(ClearMailboxCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var id = command.AccountId;
        var mailbox = await db.Mailboxes.SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new ApiErrorException("message_account_missing", 404);
        await orders.Cancel(db, new(Mailbox: id), MessageStates.Cancelled, "deleted", ct);
        if (await db.Sends(row => db.Emails.Any(email => email.Id == row.Id && email.MailboxId == id), ct))
        {
            throw new ApiErrorException("message_sending", 409);
        }
        var messages = await db
            .Emails.Where(row => row.MailboxId == id)
            .Select(row => row.Id)
            .ToArrayAsync(ct);
        var files = await MessageRows.Delete(db, messages, ct);
        await db.Conversations.Where(row => row.MailboxId == id).ExecuteDeleteAsync(ct);
        await db.Receipts.Where(row => row.MailboxId == id).ExecuteDeleteAsync(ct);
        await db.Imports.Where(row => row.MailboxId == id).ExecuteDeleteAsync(ct);
        var now = clock.GetUtcNow();
        await People.Retire(
            People.Idle(
                db,
                db.Participants.Where(row => row.Channel == MessageChannels.Email),
                now.AddTicks(1)
            ),
            now,
            ct
        );
        if (mailboxes.Find(id) == null)
        {
            await db.Reminders.Where(row => row.MailboxId == id).ExecuteDeleteAsync(ct);
            await db.Preferences.Where(row => row.AccountId == id).ExecuteDeleteAsync(ct);
            db.Mailboxes.Remove(mailbox);
        }
        else
        {
            (mailbox.KeptUtc, mailbox.KeptNotice, mailbox.CheckUtc) = (null, null, now);
            (mailbox.Checked, mailbox.Skipped, mailbox.Ignored, mailbox.Created, mailbox.Failed) = (
                0,
                0,
                0,
                0,
                0
            );
            mailbox.UpdatedUtc = now;
            mailbox.Version++;
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        foreach (var file in files)
        {
            await parcels.Forget(file);
        }
        await history.Record(
            "messages_mailbox_clear",
            EmailHistory.Target,
            [
                new("Mailbox", null, mailbox.Address),
                new("Saved copies", $"{messages.Length} messages", "Deleted"),
            ]
        );
        return true;
    }
}
