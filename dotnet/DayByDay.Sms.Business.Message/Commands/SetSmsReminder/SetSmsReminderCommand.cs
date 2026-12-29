using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.SetSmsReminder;

public sealed record SetSmsReminderCommand(string ItemKind, string ItemId, SmsReminderRequestDto Request)
    : IRequest<bool>;
