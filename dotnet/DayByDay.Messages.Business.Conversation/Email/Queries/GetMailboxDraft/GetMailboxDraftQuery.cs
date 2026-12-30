using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetMailboxDraft;

// A draft as the mailbox has it now, also one that was only written there.
internal sealed record GetMailboxDraftQuery(string RemoteDraftId, Guid? AccountId) : IRequest<EmailDraftDto>;
