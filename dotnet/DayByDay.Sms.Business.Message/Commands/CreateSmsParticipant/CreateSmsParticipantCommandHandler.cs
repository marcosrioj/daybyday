using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Encryption;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.CreateSmsParticipant;

// Finds the person with this number or keeps the number, so that nobody has to be registered before a message. It says
// nothing about whether a message to them is allowed.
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
        var row = await active.SingleOrDefaultAsync(row => row.Digest == recipient, ct);
        var added = row == null;
        if (row == null)
        {
            if (await active.CountAsync(ct) >= SmsLimits.MaxParticipants)
            {
                throw new ApiErrorException("sms_participant_limit", 409);
            }
            var id = Guid.NewGuid();
            row = new()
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
            };
            db.Participants.Add(row);
        }
        else if (name.Length > 0 && row.Name.Length == 0)
        {
            row.Name = key.SealName(row.Id, name);
            row.Version++;
            row.UpdatedUtc = now;
        }
        else
        {
            // Somebody who has a name keeps it. The list is the place to change it.
            return row.Id;
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            added ? "sms_participant_create" : "sms_participant_update",
            "Participant",
            added ? null : "Saved",
            added ? "Added" : "Name added"
        );
        return row.Id;
    }
}
