using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Encryption;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.CreateSmsParticipant;

// Adds a person. It allows no message yet: that needs a record of their consent.
internal sealed class CreateSmsParticipantCommandHandler(
    SmsStore store,
    SmsNumbers numbers,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<CreateSmsParticipantCommand, Guid>
{
    public async Task<Guid> Handle(CreateSmsParticipantCommand command, CancellationToken ct)
    {
        var name = ParticipantRules.Name(command.Request.Name);
        var language = ParticipantRules.Language(command.Request.Language);
        var key = await store.Key(ct);
        var now = clock.GetUtcNow();
        var id = Guid.NewGuid();
        await using var db = await store.Open(ct);
        var number = await numbers.Read(db, command.Request.Number, ct);
        var recipient = store.Digest(number);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if ((await store.Phone(db, ct))?.Digest == recipient)
        {
            throw new ApiErrorException("sms_own_number", 409);
        }
        var active = db.Participants.Where(row => row.RemovedUtc == null);
        if (await active.AnyAsync(row => row.Digest == recipient, ct))
        {
            throw new ApiErrorException("sms_participant_exists", 409);
        }
        if (await active.CountAsync(ct) >= SmsLimits.MaxParticipants)
        {
            throw new ApiErrorException("sms_participant_limit", 409);
        }
        db.Participants.Add(
            new()
            {
                Id = id,
                UserId = db.UserScope,
                Name = key.SealName(id, name),
                Number = key.SealNumber(id, number),
                Digest = recipient,
                Language = language,
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
            }
        );
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record("sms_participant_create", "Participant", null, "Added");
        return id;
    }
}
