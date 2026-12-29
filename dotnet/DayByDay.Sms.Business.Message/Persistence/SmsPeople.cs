using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;

namespace DayByDay.Sms.Business.Message.Persistence;

// The list of participants fills itself with every number that a user texts and with everybody who writes to them, so it
// empties itself too.
internal static class SmsPeople
{
    // Somebody who never agreed to messages and whose last conversation is gone. Their number is not needed any more, and
    // an opt-out is kept apart from the list. Whom the user blocked stays, or the block would end. The caller decides in rows
    // whether the filter of one user holds, and that counts for the whole query.
    public static IQueryable<ParticipantEntry> Idle(
        SmsDbContext db,
        IQueryable<ParticipantEntry> rows,
        DateTimeOffset before
    ) =>
        rows.Where(row =>
            row.RemovedUtc == null
            && row.BlockedUtc == null
            && row.UpdatedUtc < before
            && !db.Conversations.Any(thread => thread.ParticipantId == row.Id)
            && !db.Messages.Any(message => message.ParticipantId == row.Id)
            && !db.Consents.Any(record => record.ParticipantId == row.Id && record.Granted)
        );
}
