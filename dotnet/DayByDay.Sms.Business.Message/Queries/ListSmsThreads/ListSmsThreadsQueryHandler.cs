using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Projections;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Queries.ListSmsThreads;

// One page of the conversations, the last changed first. The database cannot read the names and texts, because they are
// encrypted, so a search opens them here and looks at the newest ones.
internal sealed class ListSmsThreadsQueryHandler(SmsStore store, SmsItems items, SmsViews views)
    : IRequestHandler<ListSmsThreadsQuery, SmsThreadPageDto>
{
    private const int MaxSearched = 2_000;
    private const int MaxSearchedTexts = 20_000;

    public async Task<SmsThreadPageDto> Handle(ListSmsThreadsQuery query, CancellationToken ct)
    {
        var filter = query.Filter;
        PageRules.Check(filter);
        if (await store.FindKey(ct) is not { } key)
        {
            return new([], false, 0);
        }
        await using var db = await store.Open(ct);
        var rows = db.Conversations.AsNoTracking();
        if (filter is { ItemKind: { } itemKind, ItemId: { } named })
        {
            // Those that began with it and those that the user linked to it. The ID of its source names a record too, and a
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
            rows = rows.Where(row => row.ParticipantId == participant);
        }
        var ordered = rows.OrderByDescending(row => row.UpdatedUtc).ThenByDescending(row => row.Id);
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
        SmsDbContext db,
        UserKey key,
        ConversationEntry[] rows,
        string search,
        CancellationToken ct
    )
    {
        var words = ControlRules.Fold(search);
        if (words.Length == 0)
        {
            return [];
        }
        var names = await db.Participants.AsNoTracking().Where(row => row.Number != "").ToArrayAsync(ct);
        var people = names.Where(row => Has(views.Label(key, row))).Select(row => row.Id).ToHashSet();
        var ids = rows.Select(row => row.Id).ToArray();
        var texts = await db
            .Messages.Where(row => row.ConversationId != null && ids.Contains(row.ConversationId.Value))
            .OrderByDescending(row => row.CreatedUtc)
            .Select(row => new
            {
                row.Id,
                Thread = row.ConversationId!.Value,
                row.Body,
                row.Direction,
                row.Kind,
            })
            .Take(MaxSearchedTexts)
            .ToArrayAsync(ct);
        var said = texts
            .Where(row => Has(views.Text(key, row.Id, row.Body, row.Direction, row.Kind)))
            .Select(row => row.Thread)
            .ToHashSet();
        // A renamed record is found by its present title and by the one that the messages were about.
        var titles = await views.Titles(rows, ct);
        var linked = await items.Linked(db, ids, ct);
        return
        [
            .. rows.Where(row =>
                said.Contains(row.Id)
                || (row.ParticipantId is { } person && people.Contains(person))
                || Has(key.OpenTitle(row.Id, row.Title))
                || (titles.GetValueOrDefault(row.Id) is { } item && Has(item.Title))
                || linked[row.Id].Any(link => Has(link.Title))
            ),
        ];

        bool Has(string text) => ControlRules.Fold(text).Contains(words, StringComparison.Ordinal);
    }
}
