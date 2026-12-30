using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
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

namespace DayByDay.Messages.Business.Conversation.Email.Commands.StartMailboxImport;

// Earlier mail is a decision of its own: turning on that new mail is saved copies nothing that was there before. The import only
// reads. Nothing is sent, sorted, answered, announced or marked as read because of it.
internal sealed class StartMailboxImportCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailHistory history,
    TimeProvider clock
) : IRequestHandler<StartMailboxImportCommand, Guid>
{
    // No mailbox of today is older.
    private static readonly DateTimeOffset First = new(1990, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public async Task<Guid> Handle(StartMailboxImportCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var now = clock.GetUtcNow();
        if (request.NoticeVersion != MessageNotices.Keeping)
        {
            throw new ApiErrorException("message_notice_changed", 409);
        }
        if (request.SinceUtc >= now || request.SinceUtc < First)
        {
            throw ApiErrorException.Rejected("invalid_message", "sinceUtc", "Choose a day in the past.");
        }
        var connected = mailboxes.Choose(command.AccountId);
        connected.Need<IEmailReader>();
        connected.Need<IEmailFeed>();
        await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var mailbox = await mailboxes.Row(db, connected, ct);
        if (mailbox.KeptUtc == null)
        {
            throw new ApiErrorException("email_not_kept", 409);
        }
        if (await MailboxImport.Active(db, mailbox.Id, ct) != null)
        {
            throw new ApiErrorException("email_import_running", 409);
        }
        var import = new ImportEntry
        {
            Id = Guid.CreateVersion7(),
            UserId = db.UserScope,
            MailboxId = mailbox.Id,
            State = ImportEntry.Waiting,
            Phase = ImportEntry.Messages,
            SinceUtc = request.SinceUtc,
            NextUtc = now,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        db.Imports.Add(import);
        // The look at new mail comes first, so that what arrived a moment ago is new mail.
        mailbox.CheckUtc = now;
        mailbox.UpdatedUtc = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            "messages_import_start",
            EmailHistory.Target,
            [
                new("Mailbox", null, mailbox.Address),
                new(
                    "Earlier mail since",
                    null,
                    request.SinceUtc.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                ),
            ]
        );
        return import.Id;
    }
}
