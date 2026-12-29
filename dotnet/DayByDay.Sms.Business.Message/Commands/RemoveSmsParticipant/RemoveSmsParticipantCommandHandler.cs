using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.RemoveSmsParticipant;

// Ends every message to this person. The conversations stay readable until their time to be deleted, and so does the
// record of consent, which proves why the earlier messages were allowed. It counts no more when the user texts the number
// again.
internal sealed class RemoveSmsParticipantCommandHandler(
    SmsStore store,
    SmsRoutes routes,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<RemoveSmsParticipantCommand, bool>
{
    public async Task<bool> Handle(RemoveSmsParticipantCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var row = await db.Participants.SingleOrDefaultAsync(
            row => row.Id == command.Id && row.RemovedUtc == null,
            ct
        ) ?? throw new ApiErrorException("sms_participant_missing", 404);
        row.RemovedUtc = now;
        row.Version++;
        row.UpdatedUtc = now;
        if (
            await store.Current(db, ct) is { } route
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
        await routes.Cancel(db, new(Recipient: row.Digest), SmsStates.Cancelled, "participant_removed", ct);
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
        await history.Record("sms_participant_delete", "Participant", "Added", "Removed");
        return true;
    }
}
