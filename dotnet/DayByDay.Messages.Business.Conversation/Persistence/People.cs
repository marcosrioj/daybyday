using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// The list of participants fills itself with every number that a user texts and with everybody who writes to them, so it
// empties itself too.
internal static class People
{
    // The channel of somebody who is on the list.
    public static async Task<string> Channel(MessagesDbContext db, Guid id, CancellationToken ct) =>
        await db
            .Participants.Where(row => row.Id == id && row.RemovedUtc == null)
            .Select(row => row.Channel)
            .SingleOrDefaultAsync(ct)
        ?? throw new ApiErrorException("message_participant_missing", 404);

    // What waits to go to this person. An order for a text message names the phone, and an email its first recipient.
    public static MessageOrders.Scope Orders(ParticipantEntry row) =>
        row.Channel == MessageChannels.Sms ? new(Recipient: row.Digest) : new(Person: row.Id);

    // Takes these people off the list, with their names and addresses.
    public static Task<int> Retire(
        IQueryable<ParticipantEntry> rows,
        DateTimeOffset now,
        CancellationToken ct
    ) =>
        rows.ExecuteUpdateAsync(
            set =>
                set.SetProperty(row => row.RemovedUtc, now)
                    .SetProperty(row => row.Name, "")
                    .SetProperty(row => row.Address, "")
                    .SetProperty(row => row.Version, row => row.Version + 1)
                    .SetProperty(row => row.UpdatedUtc, now),
            ct
        );

    // Somebody who never agreed to messages and whose last conversation is gone. Their number is not needed any more, and
    // an opt-out is kept apart from the list. Whom the user blocked stays, or the block would end. The caller decides in rows
    // whether the filter of one user holds, and that counts for the whole query.
    public static IQueryable<ParticipantEntry> Idle(
        MessagesDbContext db,
        IQueryable<ParticipantEntry> rows,
        DateTimeOffset before
    ) =>
        rows.Where(row =>
            row.RemovedUtc == null
            && row.BlockedUtc == null
            && row.UpdatedUtc < before
            && !db.Conversations.Any(thread => thread.ParticipantId == row.Id)
            && !db.Members.Any(member => member.ParticipantId == row.Id)
            && !db.Messages.Any(message => message.ParticipantId == row.Id)
            && !db.Consents.Any(record => record.ParticipantId == row.Id && record.Granted)
        );
}
