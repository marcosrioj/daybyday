using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.CreateSmsParticipant;

public sealed record CreateSmsParticipantCommand(SmsParticipantRequestDto Request) : IRequest<Guid>;
