using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CheckMailbox;

// Has new mail looked at now instead of after the usual time. False when nothing of the mailbox is read.
internal sealed record CheckMailboxCommand(Guid AccountId) : IRequest<bool>;
