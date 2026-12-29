using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.RecordSmsConsent;

public sealed record RecordSmsConsentCommand(Guid ParticipantId, SmsConsentRequestDto Request)
    : IRequest<Guid>;
