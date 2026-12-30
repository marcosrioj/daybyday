using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Erasure;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// Removes the phone, mailboxes, participants, consents, conversations, messages and files of a user when that user is removed.
// Their number goes back to the installation and waits out its quarantine. The opt-outs stay, because they are the choice of
// the people who wrote them and name no user. Nothing changes in the mailboxes themselves.
internal sealed class MessageEraser(
    IDbContextFactory<MessagesDbContext> factory,
    SmsRoutes routes,
    EmailParcels parcels
) : IUserDataEraser
{
    public string Module => "messages";

    public async Task Erase(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = userId;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var numbers = await db
            .Assignments.Where(row => row.EndedUtc == null)
            .Join(db.Lines, row => row.LineId, line => line.Id, (row, line) => new { row, line.ServiceSid })
            .AsNoTracking()
            .ToArrayAsync(ct);
        foreach (var number in numbers)
        {
            await db.LockService(number.ServiceSid, ct);
            await routes.Release(db, number.row, ct);
        }
        await MessageRows.Clear(db, ct);
        await transaction.CommitAsync(ct);
        await parcels.Clear(userId, ct);
    }
}
