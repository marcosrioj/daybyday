using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.SearchMail;

// One list call, then the headers of each message on the page. Bodies stay at the provider.
internal sealed class SearchMailQueryHandler(Mailboxes mailboxes)
    : IRequestHandler<SearchMailQuery, MailSearchPageDto>
{
    public async Task<MailSearchPageDto> Handle(SearchMailQuery query, CancellationToken ct)
    {
        var search = MailboxRules.Validate(query.Request);
        var access = await mailboxes.Require(ct);
        var page = await access.Provider.List(
            access.Token,
            search.Query,
            search.Labels,
            search.SpamTrash,
            search.Page,
            search.Limit,
            ct
        );
        var messages = await access.Provider.MetadataMany(access.Token, page.Ids, ct);
        return new MailSearchPageDto(
            messages.Select(MailProjection.Summary).ToArray(),
            page.Next,
            page.Estimate
        );
    }
}
