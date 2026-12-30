using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ClearMailbox;

// Deletes everything of a mailbox that is saved here and stops saving. The mailbox itself keeps all of it.
internal sealed record ClearMailboxCommand(Guid AccountId) : IRequest<bool>;
