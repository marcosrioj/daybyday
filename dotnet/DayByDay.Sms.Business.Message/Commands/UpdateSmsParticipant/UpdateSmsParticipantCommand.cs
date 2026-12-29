using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.UpdateSmsParticipant;

public sealed record UpdateSmsParticipantCommand(Guid Id, SmsParticipantUpdateRequestDto Request)
    : IRequest<bool>;
