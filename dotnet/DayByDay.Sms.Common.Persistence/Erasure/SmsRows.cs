using DayByDay.Sms.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Common.Persistence.Erasure;

// Deletes every row that one user owns, in the order of the foreign keys. It lives next to the tables, so that a new one is
// not forgotten. Who opted out, what was spent and which number wrote to which phone name no user and stay.
// The caller owns the transaction and scopes the context.
public static class SmsRows
{
    public static async Task Clear(SmsDbContext sms, CancellationToken ct)
    {
        await sms.Transitions.ExecuteDeleteAsync(ct);
        await sms.Attempts.ExecuteDeleteAsync(ct);
        await sms.Dispatches.ExecuteDeleteAsync(ct);
        await sms.Reminders.ExecuteDeleteAsync(ct);
        await sms.Messages.ExecuteDeleteAsync(ct);
        await sms.Links.ExecuteDeleteAsync(ct);
        await sms.Conversations.ExecuteDeleteAsync(ct);
        await sms.Consents.ExecuteDeleteAsync(ct);
        await sms.Participants.ExecuteDeleteAsync(ct);
        await sms.Verifications.ExecuteDeleteAsync(ct);
        await sms.Phones.ExecuteDeleteAsync(ct);
        await sms.Receipts.ExecuteDeleteAsync(ct);
        await sms.Assignments.ExecuteDeleteAsync(ct);
    }
}
