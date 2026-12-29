using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Encryption;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.UpdateSmsParticipant;

// Another number is another phone: what waits for the earlier one is cancelled, its codes end and a new consent is needed.
internal sealed class UpdateSmsParticipantCommandHandler(
    SmsStore store,
    SmsNumbers numbers,
    SmsRoutes routes,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<UpdateSmsParticipantCommand, bool>
{
    public async Task<bool> Handle(UpdateSmsParticipantCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var name = ParticipantRules.Name(request.Name);
        var language = ParticipantRules.Language(request.Language);
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        var number = request.Number == null ? null : await numbers.Read(db, request.Number, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var row = await db.Participants.SingleOrDefaultAsync(
            row => row.Id == command.Id && row.RemovedUtc == null,
            ct
        ) ?? throw new ApiErrorException("sms_participant_missing", 404);
        if (row.Version != request.Version)
        {
            throw ApiErrorException.Conflict;
        }
        var recipient = number == null ? row.Digest : store.Digest(number);
        var earlier = row.Digest;
        if (recipient != earlier)
        {
            if ((await store.Phone(db, ct))?.Digest == recipient)
            {
                throw new ApiErrorException("sms_own_number", 409);
            }
            if (
                await db.Participants.AnyAsync(
                    other => other.RemovedUtc == null && other.Digest == recipient,
                    ct
                )
            )
            {
                throw new ApiErrorException("sms_participant_exists", 409);
            }
            row.Number = key.SealNumber(row.Id, number!);
            row.Digest = recipient;
        }
        row.Name = key.SealName(row.Id, name);
        row.Language = language;
        row.Version++;
        row.UpdatedUtc = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        if (recipient != earlier)
        {
            await routes.End(db, new(Recipient: earlier), SmsStates.Cancelled, "phone_changed", ct);
        }
        await transaction.CommitAsync(ct);
        await history.Record(
            "sms_participant_update",
            "Participant",
            "Saved",
            recipient != earlier ? "Number changed" : "Name or language changed"
        );
        return true;
    }
}
