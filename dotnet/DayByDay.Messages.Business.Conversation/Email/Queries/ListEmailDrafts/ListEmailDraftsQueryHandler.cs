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

namespace DayByDay.Messages.Business.Conversation.Email.Queries.ListEmailDrafts;

// One list call, then the headers of each draft on the page. A draft deleted in between is skipped.
internal sealed class ListEmailDraftsQueryHandler(Mailboxes mailboxes)
    : IRequestHandler<ListEmailDraftsQuery, EmailDraftPageDto>
{
    public async Task<EmailDraftPageDto> Handle(ListEmailDraftsQuery query, CancellationToken ct)
    {
        var search = MailboxRules.Validate(query.Request);
        var session = await mailboxes.Require(query.Request.AccountId, ct);
        var mailbox = session.Use<IEmailDrafts>();
        var page = await mailbox.Drafts(session.Token, search.Query, search.Page, search.Limit, ct);
        var ids = page.Ids;
        var drafts = new EmailDraftSummaryDto?[ids.Length];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, ids.Length),
            new ParallelOptions { MaxDegreeOfParallelism = 5, CancellationToken = ct },
            async (index, token) =>
            {
                try
                {
                    var draft = await mailbox.GetDraft(session.Token, ids[index], full: false, token);
                    drafts[index] = new(draft.Id, EmailProjection.Summary(draft.Message!));
                }
                catch (ApiErrorException error) when (error.Message == "email_missing") { }
            }
        );
        return new(session.Id, [.. drafts.OfType<EmailDraftSummaryDto>()], page.Next, page.Estimate);
    }
}
