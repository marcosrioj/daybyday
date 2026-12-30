using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CopyMailboxMessages;

// The part of an import that copies messages. It reads one page.
internal sealed record CopyMailboxMessagesCommand(Guid ImportId) : IRequest<bool>;
