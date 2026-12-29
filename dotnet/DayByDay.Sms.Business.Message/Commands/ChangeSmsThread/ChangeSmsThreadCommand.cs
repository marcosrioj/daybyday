using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ChangeSmsThread;

public sealed record ChangeSmsThreadCommand(Guid Id, SmsThreadChangeRequestDto Request) : IRequest<bool>;
