using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetMailboxDraft;

internal sealed class GetMailboxDraftQueryHandler(MessageStore store, Mailboxes mailboxes)
    : IRequestHandler<GetMailboxDraftQuery, EmailDraftDto>
{
    public async Task<EmailDraftDto> Handle(GetMailboxDraftQuery query, CancellationToken ct)
    {
        var id = MailboxRules.DraftId(query.RemoteDraftId);
        var session = await mailboxes.Require(query.AccountId, ct);
        var draft = await session.Use<IEmailDrafts>().GetDraft(session.Token, id, full: true, ct);
        await using var db = await store.Open(ct);
        var saved = await db
            .Emails.Where(row => row.MailboxId == session.Id && row.DraftId == id)
            .Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(ct);
        return new(
            draft.Id,
            saved,
            EmailProjection.Message(session.Provider, draft.Message!, EmailLimits.MaxMessageText, saved)
        );
    }
}
