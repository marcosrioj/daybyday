using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ListBlocked;

// Everybody that the user blocked. They stay on this list after their conversations are gone, so that a block can always be
// taken back.
internal sealed class ListBlockedQueryHandler(MessageStore store, MessageRights rights, MessageViews views)
    : IRequestHandler<ListBlockedQuery, MessagePersonDto[]>
{
    public async Task<MessagePersonDto[]> Handle(ListBlockedQuery query, CancellationToken ct)
    {
        var channels = rights.Channels(MessageRights.Read);
        if (await store.FindKey(ct) is not { } key)
        {
            return [];
        }
        await using var db = await store.Open(ct);
        var rows = await db
            .Participants.AsNoTracking()
            .Where(row => row.BlockedUtc != null && row.RemovedUtc == null && channels.Contains(row.Channel))
            .OrderByDescending(row => row.BlockedUtc)
            .ThenBy(row => row.Id)
            .ToArrayAsync(ct);
        return [.. rows.Select(row => views.Person(key, row))];
    }
}
