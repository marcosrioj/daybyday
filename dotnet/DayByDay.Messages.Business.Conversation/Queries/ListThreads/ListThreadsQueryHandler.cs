using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ListThreads;

// One page of the conversations of every channel that the caller may read, the one with the newest message first. The database
// cannot read the names and texts, because they are encrypted, so a search opens them here and looks at the newest ones.
internal sealed class ListThreadsQueryHandler(
    MessageStore store,
    MessageRights rights,
    PlannerItems items,
    MessageViews views
) : IRequestHandler<ListThreadsQuery, MessageThreadPageDto>
{
    private const int MaxSearched = 2_000;
    private const int MaxSearchedTexts = 20_000;

    public async Task<MessageThreadPageDto> Handle(ListThreadsQuery query, CancellationToken ct)
    {
        var filter = query.Filter;
        PageRules.Check(filter);
        var channels = rights.Channels(MessageRights.Read, filter.Channel);
        if (await store.FindKey(ct) is not { } key)
        {
            return new([], false, 0);
        }
        await using var db = await store.Open(ct);
        var rows = (
            filter.AccountId is { } account
                ? MessageAccounts.Threads(db, account)
                : db.Conversations.AsNoTracking()
        ).Where(row => channels.Contains(row.Channel));
        if (filter.LinkedOnly)
        {
            rows = ConversationLinks.Linked(db, rows);
        }
        if (filter is { ItemKind: { } itemKind, ItemId: { } named })
        {
            // Those that are about it and those that the user linked to it. The ID of its source names a record too, and a
            // deleted one is known by its own ID only.
            var itemId = (await items.Find(itemKind, named, ct))?.Id ?? named;
            rows = rows.Where(row =>
                (row.ItemKind == itemKind && row.ItemId == itemId)
                || db.Links.Any(link =>
                    link.ConversationId == row.Id && link.ItemKind == itemKind && link.ItemId == itemId
                )
            );
        }
        if (filter.Kind is { } kind)
        {
            rows = rows.Where(row => row.Kind == kind);
        }
        if (filter.State is { } state)
        {
            rows = rows.Where(row => row.State == state);
        }
        if (filter.Unread)
        {
            rows = rows.Where(row => row.Unread > 0);
        }
        if (filter.NeedsReview)
        {
            rows = rows.Where(row => row.NeedsReview);
        }
        if (filter.ParticipantId is { } participant)
        {
            rows = rows.Where(row =>
                row.ParticipantId == participant
                || db.Members.Any(member =>
                    member.ConversationId == row.Id && member.ParticipantId == participant
                )
            );
        }
        var ordered = rows.OrderByDescending(row => row.LastUtc).ThenByDescending(row => row.Id);
        if (string.IsNullOrWhiteSpace(filter.Search))
        {
            var total = await rows.CountAsync(ct);
            var page = await ordered.Skip(filter.Offset).Take(filter.Limit).ToArrayAsync(ct);
            return new(await views.Threads(db, key, page, ct), filter.Offset + page.Length < total, total);
        }
        var found = await Search(
            db,
            key,
            await ordered.Take(MaxSearched).ToArrayAsync(ct),
            filter.Search,
            ct
        );
        var part = found.Skip(filter.Offset).Take(filter.Limit).ToArray();
        return new(
            await views.Threads(db, key, part, ct),
            filter.Offset + part.Length < found.Length,
            found.Length
        );
    }

    private async Task<ConversationEntry[]> Search(
        MessagesDbContext db,
        UserKey key,
        ConversationEntry[] rows,
        string search,
        CancellationToken ct
    )
    {
        var words = TextRules.Fold(search);
        if (words.Length == 0)
        {
            return [];
        }
        var names = await db.Participants.AsNoTracking().Where(row => row.Address != "").ToArrayAsync(ct);
        var people = names
            .Where(row => Has(views.Label(key, row)) || HasAddress(key, row, words))
            .Select(row => row.Id)
            .ToHashSet();
        var ids = rows.Select(row => row.Id).ToArray();
        var joined = (
            await db.Members.AsNoTracking().Where(row => ids.Contains(row.ConversationId)).ToArrayAsync(ct)
        )
            .Where(row => people.Contains(row.ParticipantId))
            .Select(row => row.ConversationId)
            .ToHashSet();
        // A renamed record is found by its present title and by the one that the messages were about.
        var titles = await views.Titles(rows, ct);
        var linked = await items.Linked(db, ids, ct);
        var found = rows.Where(row =>
                (row.ParticipantId is { } person && people.Contains(person))
                || joined.Contains(row.Id)
                || Has(key.OpenTitle(row.Id, row.Title))
                || (titles.GetValueOrDefault(row.Id) is { } item && Has(item.Title))
                || linked[row.Id].Any(link => Has(link.Title))
            )
            .Select(row => row.Id)
            .ToHashSet();
        // One text at a time, because an email can be long and there can be many of them.
        var texts = db
            .Messages.Where(row => row.ConversationId != null && ids.Contains(row.ConversationId.Value))
            .OrderByDescending(row => row.CreatedUtc)
            .Select(row => new
            {
                row.Id,
                Thread = row.ConversationId!.Value,
                row.Channel,
                row.Body,
                row.Direction,
                row.Kind,
            })
            .Take(MaxSearchedTexts)
            .AsAsyncEnumerable();
        await foreach (var row in texts.WithCancellation(ct))
        {
            if (
                !found.Contains(row.Thread)
                && Has(views.Text(key, row.Id, row.Channel, row.Body, row.Direction, row.Kind))
            )
            {
                found.Add(row.Thread);
            }
        }
        return [.. rows.Where(row => found.Contains(row.Id))];

        bool Has(string text) => TextRules.Fold(text).Contains(words, StringComparison.Ordinal);
    }

    // An email address is on every message, so it is no secret of the page. A number is found by its label only.
    private static bool HasAddress(UserKey key, ParticipantEntry row, string words) =>
        row.Channel == MessageChannels.Email
        && TextRules.Fold(key.OpenAddress(row.Id, row.Address)).Contains(words, StringComparison.Ordinal);
}
