using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.PlanReminder;

// Reads the record of one reminder again and orders its message when it is time. False when nothing was due.
internal sealed record PlanReminderCommand(Guid ReminderId) : IRequest<bool>;
