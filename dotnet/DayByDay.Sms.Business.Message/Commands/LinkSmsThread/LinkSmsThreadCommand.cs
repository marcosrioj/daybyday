using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.LinkSmsThread;

// Linked false takes the link away.
public sealed record LinkSmsThreadCommand(Guid ThreadId, string ItemKind, string ItemId, bool Linked)
    : IRequest<bool>;
