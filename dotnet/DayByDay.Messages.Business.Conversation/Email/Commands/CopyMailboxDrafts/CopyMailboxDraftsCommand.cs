using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CopyMailboxDrafts;

// The part of an import that finds the drafts of the mailbox. It reads one page.
internal sealed record CopyMailboxDraftsCommand(Guid ImportId) : IRequest<bool>;
