using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.AdoptEmailDraft;

// Takes a draft that somebody wrote in the mailbox over, so that it can be changed, sent and deleted here. The answer is its
// ID here.
internal sealed record AdoptEmailDraftCommand(string RemoteId, Guid? AccountId) : IRequest<Guid>;
