using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.KeepMailbox;

// Whether new mail of a mailbox is saved here is a decision of its own, apart from what OpenAI may do with it. The user sees what
// is kept and for how long before they agree. Turning it off keeps what is here until it is deleted or its time is over.
internal sealed class KeepMailboxCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailHistory history,
    TimeProvider clock
) : IRequestHandler<KeepMailboxCommand, bool>
{
    public async Task<bool> Handle(KeepMailboxCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (request.Keep && request.NoticeVersion != MessageNotices.Keeping)
        {
            throw new ApiErrorException("message_notice_changed", 409);
        }
        var connected = mailboxes.Choose(command.AccountId);
        if (request.Keep)
        {
            connected.Need<IEmailFeed>();
        }
        // Nothing is ever kept without the key of the user.
        await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var row = await mailboxes.Row(db, connected, ct);
        var before = row.KeptUtc != null;
        var now = clock.GetUtcNow();
        row.KeptUtc = request.Keep ? row.KeptUtc ?? now : null;
        row.KeptNotice = request.Keep ? MessageNotices.Keeping : null;
        row.CheckUtc = now;
        row.UpdatedUtc = now;
        row.Version++;
        if (!request.Keep && await MailboxImport.Active(db, row.Id, ct) is { } import)
        {
            MailboxImport.Finish(import, ImportEntry.Cancelled, now);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (before != request.Keep)
        {
            await history.Record(
                "messages_settings_update",
                EmailHistory.Target,
                [
                    new("Mailbox", null, row.Address),
                    new("New mail is saved", before ? "Yes" : "No", request.Keep ? "Yes" : "No"),
                ]
            );
        }
        return true;
    }
}
