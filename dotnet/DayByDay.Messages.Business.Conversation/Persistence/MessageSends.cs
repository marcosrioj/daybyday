using System.Linq.Expressions;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// Whether a message is on its way, or somebody still looks for the answer that was lost. Its rows are the only proof of it, so
// nothing deletes them until that is over.
internal static class MessageSends
{
    public static Task<bool> Sends(
        this MessagesDbContext db,
        Expression<Func<MessageEntry, bool>> which,
        CancellationToken ct
    ) =>
        db
            .Messages.Where(which)
            .AnyAsync(
                row =>
                    db.Dispatches.Any(order => order.Id == row.Id && order.State == DispatchEntry.Sending)
                    || (
                        row.State == MessageStates.Unknown
                        && db.Attempts.Any(attempt =>
                            attempt.DispatchId == row.Id && attempt.NextCheckUtc != null
                        )
                    ),
                ct
            );
}
