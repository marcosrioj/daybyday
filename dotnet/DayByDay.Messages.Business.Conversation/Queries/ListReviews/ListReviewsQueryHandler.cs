using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ListReviews;

// Messages that did nothing, because no single conversation was certain or because something else has to be decided first.
internal sealed class ListReviewsQueryHandler(MessageStore store, MessageRights rights, MessageViews views)
    : IRequestHandler<ListReviewsQuery, MessageReviewPageDto>
{
    public async Task<MessageReviewPageDto> Handle(ListReviewsQuery query, CancellationToken ct)
    {
        PageRules.Check(query.Offset, query.Limit);
        var channels = rights.Channels(MessageRights.Read);
        if (await store.FindKey(ct) is not { } key)
        {
            return new([], false, 0);
        }
        await using var db = await store.Open(ct);
        var rows = db
            .Messages.AsNoTracking()
            .Where(row => row.ConversationId == null && row.NeedsReview && channels.Contains(row.Channel));
        var total = await rows.CountAsync(ct);
        var page = await rows.OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .ToArrayAsync(ct);
        return new(await views.Messages(db, key, page, ct), query.Offset + page.Length < total, total);
    }
}
