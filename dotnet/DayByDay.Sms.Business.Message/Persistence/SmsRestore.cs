using System.Data.Common;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Models.Sms.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Persistence;

// The tasks and events of the user are about to be replaced. What was planned about the earlier ones is cancelled and their
// conversations close, so no reply is about them any more. An archive holds no phone, no consent and no message, so those
// stay as they are now, with every opt-out. A reminder stays on its item and takes its time from the restored record.
internal sealed class SmsRestore(SmsRoutes routes, TimeProvider clock) : IUserRestoreListener
{
    public string Module => "sms";

    public async Task Reset(Guid userId, DbTransaction transaction, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = ModuleDbContext.Create<SmsDbContext>(transaction.Connection!);
        await db.Database.UseTransactionAsync(transaction, ct);
        db.UserScope = userId;
        await db.LockUser(ct);
        await routes.Cancel(db, new(), SmsStates.Cancelled, "restored", ct);
        await db
            .Conversations.Where(row => row.State == ConversationEntry.Open)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, ConversationEntry.Closed)
                        .SetProperty(row => row.Version, row => row.Version + 1)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        await db
            .Reminders.Where(row => row.State == ReminderEntry.Active)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, now), ct);
    }
}
