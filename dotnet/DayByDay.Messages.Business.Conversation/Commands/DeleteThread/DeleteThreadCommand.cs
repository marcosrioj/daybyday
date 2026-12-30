using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.DeleteThread;

// Deletes what DayByDay saved of an email conversation. The mailbox keeps it.
internal sealed record DeleteThreadCommand(Guid Id) : IRequest<bool>;
