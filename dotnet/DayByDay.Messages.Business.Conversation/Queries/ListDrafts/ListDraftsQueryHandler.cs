using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ListDrafts;

// The drafts that DayByDay saved, the last changed first.
internal sealed class ListDraftsQueryHandler(MessageStore store, MessageRights rights, MessageViews views)
    : IRequestHandler<ListDraftsQuery, MessageDraftPageDto>
{
    public async Task<MessageDraftPageDto> Handle(ListDraftsQuery query, CancellationToken ct)
    {
        var filter = query.Filter;
        PageRules.Check(filter.Offset, filter.Limit);
        var channels = rights.Channels(MessageRights.Read, filter.Channel);
        if (await store.FindKey(ct) is not { } key)
        {
            return new([], false, 0);
        }
        await using var db = await store.Open(ct);
        var rows = db
            .Messages.AsNoTracking()
            .Where(row => row.State == MessageStates.Draft && channels.Contains(row.Channel));
        if (filter.AccountId is { } account)
        {
            var threads = MessageAccounts.Threads(db, account);
            rows = rows.Where(row => threads.Any(thread => thread.Id == row.ConversationId));
        }
        var total = await rows.CountAsync(ct);
        var page = await rows.OrderByDescending(row => row.UpdatedUtc)
            .ThenByDescending(row => row.Id)
            .Skip(filter.Offset)
            .Take(filter.Limit)
            .ToArrayAsync(ct);
        return new(await views.Drafts(db, key, page, ct), filter.Offset + page.Length < total, total);
    }
}
