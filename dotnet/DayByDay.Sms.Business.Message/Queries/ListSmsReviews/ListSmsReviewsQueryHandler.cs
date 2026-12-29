using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Queries.ListSmsReviews;

// Messages that did nothing, because no single conversation was certain or because something else has to be decided first.
internal sealed class ListSmsReviewsQueryHandler(SmsStore store, SmsViews views)
    : IRequestHandler<ListSmsReviewsQuery, SmsReviewPageDto>
{
    public async Task<SmsReviewPageDto> Handle(ListSmsReviewsQuery query, CancellationToken ct)
    {
        PageRules.Check(query.Offset, query.Limit);
        if (await store.FindKey(ct) is not { } key)
        {
            return new([], false, 0);
        }
        await using var db = await store.Open(ct);
        var rows = db.Messages.AsNoTracking().Where(row => row.ConversationId == null && row.NeedsReview);
        var total = await rows.CountAsync(ct);
        var page = await rows.OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .ToArrayAsync(ct);
        return new(await views.Messages(db, key, page, ct), query.Offset + page.Length < total, total);
    }
}
