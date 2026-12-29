using System.Data.Common;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Persistence;

// Encrypts the phones, names, titles and texts of a user with their new key. Digests of phones and codes are made with the
// installation key, so they stay as they are and replies still find their conversation.
internal sealed class SmsSealer : IUserDataSealer
{
    public string Module => "sms";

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
        await using var db = ModuleDbContext.Create<SmsDbContext>(transaction.Connection!);
        await db.Database.UseTransactionAsync(transaction, ct);
        db.UserScope = userId;
        await db.LockUser(ct);
        await db.Rewrite(db.Phones, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Verifications, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Participants, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Consents, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Conversations, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Messages, row => row.Rekey(current, next), ct);
        await db.Rewrite(db.Dispatches, row => row.Rekey(current, next), ct);
    }
}
