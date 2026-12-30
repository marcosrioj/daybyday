using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.MarkNotificationsRead;

// Reads some lines of the bell, or all of them without any IDs.
internal sealed record MarkNotificationsReadCommand(Guid[] Ids) : IRequest<bool>;
