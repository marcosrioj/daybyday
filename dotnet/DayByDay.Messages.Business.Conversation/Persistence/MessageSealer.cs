using System.Data.Common;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// Encrypts the phones, addresses, names, subjects and texts of a user with their new key. Digests are made with the
// installation key, so they stay as they are and answers still find their conversation. A file in the object store has a key
// of its own, and only that key is encrypted again.
internal sealed class MessageSealer : IUserDataSealer
{
    public string Module => "messages";

    public async Task Seal(
        Guid userId,
        UserKey? current,
        UserKey next,
        DbTransaction transaction,
        CancellationToken ct
    )
    {
        // Nothing here is saved before the user has a key.
        if (current == null)
        {
            return;
        }
        await using var db = ModuleDbContext.Create<MessagesDbContext>(transaction.Connection!);
        await db.Database.UseTransactionAsync(transaction, ct);
        db.UserScope = userId;
        await db.LockUser(ct);
        await db.Rewrite(db.Phones, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Verifications, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Participants, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Consents, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Conversations, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Messages, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Emails, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Attachments, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Dispatches, row => row.Rekey(current, next), ct);
    }
}
