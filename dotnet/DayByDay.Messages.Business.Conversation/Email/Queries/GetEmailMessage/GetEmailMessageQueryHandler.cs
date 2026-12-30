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

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailMessage;

internal sealed class GetEmailMessageQueryHandler(MessageStore store, Mailboxes mailboxes)
    : IRequestHandler<GetEmailMessageQuery, EmailMessageDto>
{
    public async Task<EmailMessageDto> Handle(GetEmailMessageQuery query, CancellationToken ct)
    {
        var id = MailboxRules.RemoteId(query.RemoteId);
        var session = await mailboxes.Require(query.AccountId, ct);
        var message = await session.Use<IEmailReader>().Get(session.Token, id, ct);
        await using var db = await store.Open(ct);
        var saved = await db
            .Emails.Where(row => row.MailboxId == session.Id && row.ExternalId == id)
            .Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(ct);
        return EmailProjection.Message(session.Provider, message, EmailLimits.MaxMessageText, saved);
    }
}
