using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailDraft;

// The draft as it would be sent now, also after somebody changed it in the mailbox.
internal sealed class GetEmailDraftQueryHandler(EmailDrafts drafts, EmailOutbox outbox)
    : IRequestHandler<GetEmailDraftQuery, MessageDraftDto>
{
    public async Task<MessageDraftDto> Handle(GetEmailDraftQuery query, CancellationToken ct)
    {
        var draft = await drafts.Open(query.Id, ct);
        return new(
            draft.Id,
            draft.ThreadId,
            draft.Letter.Own,
            false,
            draft.Version,
            draft.UpdatedUtc,
            outbox.Preview(draft.Session, draft.Letter, draft.Name, draft.Problem)
        );
    }
}
