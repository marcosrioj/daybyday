using System.Data.Common;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// The tasks and events of the user are about to be replaced. What waits to be sent is cancelled, so nothing goes out a second
// time or about an earlier record. A text conversation closes, so no reply is about that record any more. An email
// conversation goes on, as its thread does in the mailbox, and forgets what was agreed. An archive holds no phone, no
// mailbox, no consent and no message, so those stay as they are now, with every opt-out. A reminder stays on its item and
// takes its time from the restored record.
internal sealed class MessageRestore(MessageOrders orders, TimeProvider clock) : IUserRestoreListener
{
    public string Module => "messages";

    public async Task Reset(Guid userId, DbTransaction transaction, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = ModuleDbContext.Create<MessagesDbContext>(transaction.Connection!);
        await db.Database.UseTransactionAsync(transaction, ct);
        db.UserScope = userId;
        await db.LockUser(ct);
        await orders.Cancel(db, new(), MessageStates.Cancelled, "restored", ct);
        await db
            .Conversations.Where(row => row.Channel == MessageChannels.Email && row.ItemKind != null)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Facts, "")
                        .SetProperty(row => row.ConfirmedUtc, (DateTimeOffset?)null)
                        .SetProperty(row => row.Version, row => row.Version + 1),
                ct
            );
        await db
            .Members.Where(row => row.ConfirmedUtc != null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.ConfirmedUtc, (DateTimeOffset?)null), ct);
        await db
            .Conversations.Where(row =>
                row.Channel == MessageChannels.Sms && row.State == ConversationEntry.Open
            )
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
