using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Persistence;

// The provider refused a message because the person opted out there. DayByDay did not know it, for example because the
// opt-out came before this database, so it is kept here as well. The caller owns the transaction.
internal static class SmsOptOuts
{
    public static async Task Refused(
        SmsDbContext db,
        string provider,
        string serviceSid,
        string recipient,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        await db.LockService(serviceSid, ct);
        if (
            await db.Suppressions.AnyAsync(
                row =>
                    row.Provider == provider
                    && row.ServiceSid == serviceSid
                    && row.Recipient == recipient
                    && row.LiftedUtc == null,
                ct
            )
        )
        {
            return;
        }
        db.Suppressions.Add(
            new()
            {
                Id = Guid.NewGuid(),
                Provider = provider,
                ServiceSid = serviceSid,
                Recipient = recipient,
                Reason = SuppressionEntry.Refused,
                CreatedUtc = now,
            }
        );
        await db.SaveChangesAsync(ct);
    }
}
