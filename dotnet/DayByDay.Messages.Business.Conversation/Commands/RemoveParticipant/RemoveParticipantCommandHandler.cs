using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.RemoveParticipant;

// Ends every message to this person. The conversations stay readable until their time to be deleted, and so does the
// record of consent, which proves why the earlier messages were allowed. It counts no more when the user texts the number
// again.
internal sealed class RemoveParticipantCommandHandler(
    SmsStore store,
    MessageRights rights,
    MessageOrders orders,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<RemoveParticipantCommand, bool>
{
    public async Task<bool> Handle(RemoveParticipantCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var row = await db.Participants.SingleOrDefaultAsync(
            row => row.Id == command.Id && row.RemovedUtc == null,
            ct
        ) ?? throw new ApiErrorException("message_participant_missing", 404);
        rights.Require(row.Channel, MessageRights.Write);
        row.RemovedUtc = now;
        row.Version++;
        row.UpdatedUtc = now;
        if (
            row.Channel == MessageChannels.Sms
            && await store.Current(db, ct) is { } route
            && await store.Latest(db, route.Line, row.Digest, SmsPurposes.Appointments, ct)
                is { Granted: true }
        )
        {
            db.Consents.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    UserId = db.UserScope,
                    ParticipantId = row.Id,
                    Recipient = row.Digest,
                    LineId = route.Line.Id,
                    Generation = route.Line.Generation,
                    Purpose = SmsPurposes.Appointments,
                    Granted = false,
                    Method = ConsentEntry.Web,
                    Notice = SmsNotice.Version,
                    ObtainedUtc = now,
                    RecordedUtc = now,
                }
            );
        }
        await db.SaveChangesAsync(ct);
        await orders.Cancel(db, People.Orders(row), MessageStates.Cancelled, "participant_removed", ct);
        await db
            .Conversations.Where(item => item.ParticipantId == row.Id && item.State == ConversationEntry.Open)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(item => item.State, ConversationEntry.Closed)
                        .SetProperty(item => item.Version, item => item.Version + 1)
                        .SetProperty(item => item.UpdatedUtc, now),
                ct
            );
        await transaction.CommitAsync(ct);
        await history.Record("messages_person_delete", "Participant", "Added", "Removed");
        return true;
    }
}
