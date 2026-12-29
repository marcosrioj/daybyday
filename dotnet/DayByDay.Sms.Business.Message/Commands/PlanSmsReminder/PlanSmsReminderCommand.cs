using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.PlanSmsReminder;

// Reads the record of one reminder again and orders its message when it is time. False when nothing was due.
internal sealed record PlanSmsReminderCommand(Guid ReminderId) : IRequest<bool>;
