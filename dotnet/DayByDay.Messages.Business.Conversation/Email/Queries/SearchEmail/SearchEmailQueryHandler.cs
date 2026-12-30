using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.SearchEmail;

// One list call, then the headers of each message on the page. Nothing of it is saved.
internal sealed class SearchEmailQueryHandler(Mailboxes mailboxes)
    : IRequestHandler<SearchEmailQuery, EmailSearchPageDto>
{
    public async Task<EmailSearchPageDto> Handle(SearchEmailQuery query, CancellationToken ct)
    {
        var search = MailboxRules.Validate(query.Request);
        var session = await mailboxes.Require(query.Request.AccountId, ct);
        var reader = session.Use<IEmailReader>();
        var page = await reader.List(
            session.Token,
            search.Query,
            search.Labels,
            search.SpamTrash,
            search.Page,
            search.Limit,
            ct
        );
        var messages = await reader.MetadataMany(session.Token, page.Ids, ct);
        return new(session.Id, [.. messages.Select(EmailProjection.Summary)], page.Next, page.Estimate);
    }
}
