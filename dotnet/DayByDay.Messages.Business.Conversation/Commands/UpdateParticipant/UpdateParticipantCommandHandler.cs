using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.UpdateParticipant;

// Another number is another phone: what waits for the earlier one is cancelled and no consent counts for it. The address of
// somebody who writes email is who they are, so only their name and language change.
internal sealed class UpdateParticipantCommandHandler(
    SmsStore store,
    MessageRights rights,
    SmsNumbers numbers,
    MessageOrders orders,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<UpdateParticipantCommand, bool>
{
    public async Task<bool> Handle(UpdateParticipantCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var name = ParticipantRules.Name(request.Name);
        var language = ParticipantRules.Language(request.Language);
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        var channel = await People.Channel(db, command.Id, ct);
        rights.Require(channel, MessageRights.Write);
        if (request.Number != null && channel != MessageChannels.Sms)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "number",
                "An email address does not change. Leave the number out."
            );
        }
        var number = request.Number == null ? null : await numbers.Read(db, request.Number, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var row = await db.Participants.SingleOrDefaultAsync(
            row => row.Id == command.Id && row.RemovedUtc == null,
            ct
        ) ?? throw new ApiErrorException("message_participant_missing", 404);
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
                    other =>
                        other.Channel == row.Channel && other.RemovedUtc == null && other.Digest == recipient,
                    ct
                )
            )
            {
                throw new ApiErrorException("message_participant_exists", 409);
            }
            row.Address = key.SealAddress(row.Id, number!);
            row.Digest = recipient;
        }
        row.Name = key.SealName(row.Id, name);
        row.Language = language;
        row.Version++;
        row.UpdatedUtc = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        if (recipient != earlier)
        {
            await orders.Cancel(db, new(Recipient: earlier), MessageStates.Cancelled, "phone_changed", ct);
        }
        await transaction.CommitAsync(ct);
        await history.Record(
            "messages_person_update",
            "Participant",
            "Saved",
            recipient != earlier ? "Number changed" : "Name or language changed"
        );
        return true;
    }
}
