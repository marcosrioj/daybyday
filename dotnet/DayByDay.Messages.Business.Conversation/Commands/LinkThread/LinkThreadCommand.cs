using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.LinkThread;

// Linked false takes the link away.
public sealed record LinkThreadCommand(Guid ThreadId, string ItemKind, string ItemId, bool Linked)
    : IRequest<bool>;
