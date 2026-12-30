using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailPreview;

// Reads and checks everything as a send does, and sends nothing.
internal sealed class GetEmailPreviewQueryHandler(
    Mailboxes mailboxes,
    PlannerItems items,
    EmailLetters letters,
    EmailOutbox outbox
) : IRequestHandler<GetEmailPreviewQuery, EmailPreviewDto>
{
    public async Task<EmailPreviewDto> Handle(GetEmailPreviewQuery query, CancellationToken ct)
    {
        var session = await mailboxes.Require(query.Request.AccountId, ct);
        await items.Named(query.Request.ItemKind, query.Request.ItemId, ct);
        return outbox.Preview(session, await letters.New(session, query.Request, ct), "").Email!;
    }
}
