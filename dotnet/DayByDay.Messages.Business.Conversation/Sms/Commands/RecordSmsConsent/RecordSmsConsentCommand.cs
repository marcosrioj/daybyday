using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsConsent;

public sealed record RecordSmsConsentCommand(Guid ParticipantId, SmsConsentRequestDto Request)
    : IRequest<Guid>;
