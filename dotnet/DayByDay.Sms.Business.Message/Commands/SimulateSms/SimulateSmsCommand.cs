using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.SimulateSms;

public sealed record SimulateSmsCommand(SmsSimulationRequestDto Request) : IRequest<bool>;
