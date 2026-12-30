using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.SyncMailbox;

// Reads what changed in one mailbox since the last look.
internal sealed record SyncMailboxCommand(Guid MailboxId) : IRequest<bool>;
