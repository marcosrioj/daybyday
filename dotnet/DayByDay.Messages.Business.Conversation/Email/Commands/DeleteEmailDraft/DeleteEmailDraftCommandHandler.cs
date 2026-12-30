using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.DeleteEmailDraft;

// A draft that nobody sent leaves nothing behind, here and in the mailbox. A conversation that holds no other message goes with
// it.
internal sealed class DeleteEmailDraftCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailDrafts drafts,
    EmailParcels parcels,
    EmailHistory history
) : IRequestHandler<DeleteEmailDraftCommand, bool>
{
    public async Task<bool> Handle(DeleteEmailDraftCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var (saved, row) = await EmailDrafts.Find(db, command.Id, ct);
        EmailLetter letter;
        if (mailboxes.Find(row.MailboxId) == null)
        {
            // Without the account only the copy here can go.
            letter = EmailDrafts.Letter(await store.Key(ct), saved, row);
        }
        else
        {
            var draft = await drafts.Open(command.Id, ct);
            letter = draft.Letter;
            if (draft is { RemoteId: { } remote, Gone: false })
            {
                var session = draft.Usable().Session;
                await session.Use<IEmailDrafts>().DeleteDraft(session.Token, remote, ct);
            }
        }
        ct = CancellationToken.None;
        db.ChangeTracker.Clear();
        string? stored;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockUser(ct);
            var (message, email) = await EmailDrafts.Find(db, command.Id, ct);
            stored = email.ContentKey;
            db.Messages.Remove(message);
            await db.SaveChangesAsync(ct);
            await db
                .Conversations.Where(row =>
                    row.Id == saved.ConversationId && !db.Messages.Any(item => item.ConversationId == row.Id)
                )
                .ExecuteDeleteAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await parcels.Forget(stored);
        await history.Record(
            "messages_draft_delete",
            null,
            command.Id,
            EmailHistory.Outgoing(letter).Select(field => new FieldChange(field.Field, field.After, null))
        );
        return true;
    }
}
