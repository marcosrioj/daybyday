using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Commands.RunMessages;
using DayByDay.Messages.Business.Conversation.Simulation;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Commands.AcceptSms;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.SimulateSms;

// Writes a message as if it came from the user's phone, from a participant's or from a sender that the user never texted. From
// here on it goes the same way as a real one, so what works here works with a provider. Outside simulation nobody can put
// words in another person's mouth.
internal sealed class SimulateSmsCommandHandler(SmsStore store, SmsPolicy policy, ISender sender)
    : IRequestHandler<SimulateSmsCommand, bool>
{
    private const int MaxInbound = 1_600;

    public async Task<bool> Handle(SimulateSmsCommand command, CancellationToken ct)
    {
        if (!policy.Simulated)
        {
            throw new ApiErrorException("sms_simulation_only", 409);
        }
        var text = command.Request.Text ?? "";
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxInbound)
        {
            throw ApiErrorException.Rejected("invalid_message", "text", $"Use 1 to {MaxInbound} characters.");
        }
        if (command.Request is { ParticipantId: not null, Number: not null })
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "number",
                "Use participantId or number, not both."
            );
        }
        var stranger = command.Request.Number is { } typed ? PhoneRules.Simulated(typed) : null;
        var key = await store.Key(ct);
        string number;
        LineEntry line;
        await using (var db = await store.Open(ct))
        {
            line = (await store.Current(db, ct))?.Line
                ?? throw new ApiErrorException("sms_number_required", 409);
            if (stranger != null)
            {
                number = stranger;
            }
            else if (command.Request.ParticipantId is { } id)
            {
                var participant = await db
                    .Participants.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == id && row.RemovedUtc == null, ct)
                    ?? throw new ApiErrorException("message_participant_missing", 404);
                number = key.OpenAddress(participant.Id, participant.Address);
            }
            else
            {
                var phone = await store.Phone(db, ct)
                    ?? throw new ApiErrorException("sms_phone_required", 409);
                number = key.OpenPhone(phone.Id, phone.Number);
            }
        }
        await sender.Send(
            new AcceptSmsCommand(
                new(
                    LineEntry.Simulated,
                    SimulatedSms.AccountId,
                    "SM" + SmsOutbox.Reference(),
                    line.ServiceSid,
                    number,
                    line.Phone,
                    text,
                    0,
                    SegmentRules.Measure(text).Segments,
                    null
                )
            ),
            ct
        );
        return await sender.Send(new RunMessagesCommand(), ct);
    }
}
