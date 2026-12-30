using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.SimulateSms;

public sealed record SimulateSmsCommand(SmsSimulationRequestDto Request) : IRequest<bool>;
