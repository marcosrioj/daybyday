using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.ListMailDrafts;

// One list call, then the headers of each draft on the page. A draft deleted in between is skipped.
internal sealed class ListMailDraftsQueryHandler(Mailboxes mailboxes)
    : IRequestHandler<ListMailDraftsQuery, MailDraftPageDto>
{
    public async Task<MailDraftPageDto> Handle(ListMailDraftsQuery query, CancellationToken ct)
    {
        var search = MailboxRules.Validate(query.Request);
        var access = await mailboxes.Require(ct);
        var page = await access.Provider.Drafts(access.Token, search.Query, search.Page, search.Limit, ct);
        var ids = page.Ids;
        var drafts = new MailDraftSummaryDto?[ids.Length];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, ids.Length),
            new ParallelOptions { MaxDegreeOfParallelism = 5, CancellationToken = ct },
            async (index, token) =>
            {
                try
                {
                    var draft = await access.Provider.GetDraft(access.Token, ids[index], full: false, token);
                    drafts[index] = new MailDraftSummaryDto(draft.Id, MailProjection.Summary(draft.Message!));
                }
                catch (ApiErrorException error) when (error.Message == "mail_missing") { }
            }
        );
        return new MailDraftPageDto(drafts.OfType<MailDraftSummaryDto>().ToArray(), page.Next, page.Estimate);
    }
}
