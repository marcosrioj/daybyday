using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Erasure;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Persistence;

// Removes the phone, participants, consents, conversations and messages of a user when that user is removed. Their number
// goes back to the installation and waits out its quarantine. The opt-outs stay, because they are the choice of the people
// who wrote them and name no user.
internal sealed class SmsEraser(IDbContextFactory<SmsDbContext> factory, SmsRoutes routes) : IUserDataEraser
{
    public string Module => "sms";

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
        await SmsRows.Clear(db, ct);
        await transaction.CommitAsync(ct);
    }
}
