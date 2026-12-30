using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// Finds the mailbox that something about a saved email has to go through. An answer goes out where the email came in, and a
// caller who names another mailbox is told so.
internal sealed class EmailAccounts(MessageStore store, Mailboxes mailboxes, PlannerItems items)
{
    public async Task<EmailSession> Of(EmailLetters.Origin origin, Guid? account, CancellationToken ct)
    {
        if (origin.Id is not { } id)
        {
            return await mailboxes.Require(account, ct);
        }
        if (origin.RemoteId != null)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "remoteId",
                "Name the message by messageId or by remoteId, not both."
            );
        }
        await using var db = await store.Open(ct);
        var mailbox = await db
            .Emails.Where(row => row.Id == id)
            .Select(row => (Guid?)row.MailboxId)
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiErrorException("message_missing", 404);
        return account == null || account == mailbox
            ? await mailboxes.Require(mailbox, ct)
            : throw new ApiErrorException("message_account_mismatch", 409);
    }

    // The task or event of the conversation that a message is in, or null.
    public async Task<PlannerItem?> About(MessagesDbContext db, Guid message, CancellationToken ct)
    {
        var thread = await db
            .Conversations.AsNoTracking()
            .Where(row => db.Messages.Any(item => item.Id == message && item.ConversationId == row.Id))
            .Select(row => new { row.ItemKind, row.ItemId })
            .SingleOrDefaultAsync(ct);
        return await items.Find(thread?.ItemKind, thread?.ItemId, ct);
    }
}
