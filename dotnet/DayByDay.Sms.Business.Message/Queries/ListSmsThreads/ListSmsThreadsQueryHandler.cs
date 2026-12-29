using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Projections;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Queries.ListSmsThreads;

// One page of the conversations, the last changed first. The database cannot read the titles, names and texts, because they
// are encrypted, so a search opens them here and looks at the newest ones.
internal sealed class ListSmsThreadsQueryHandler(SmsStore store, SmsViews views)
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
        if (filter.ItemKind != null)
        {
            rows = rows.Where(row => row.ItemKind == filter.ItemKind && row.ItemId == filter.ItemId);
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

    // Only what the caller is shown is searched, so that no search confirms a guessed code.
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
        var names = await db.Participants.AsNoTracking().Where(row => row.Name != "").ToArrayAsync(ct);
        var people = names
            .Where(row => Has(key.OpenName(row.Id, row.Name)))
            .Select(row => row.Id)
            .ToHashSet();
        var ids = rows.Select(row => row.Id).ToArray();
        var texts = await db
            .Messages.Where(row => row.ConversationId != null && ids.Contains(row.ConversationId.Value))
            .OrderByDescending(row => row.CreatedUtc)
            .Select(row => new
            {
                row.Id,
                Thread = row.ConversationId!.Value,
                row.Body,
            })
            .Take(MaxSearchedTexts)
            .ToArrayAsync(ct);
        var shown = await views.Show(db, [.. texts.Select(row => key.OpenBody(row.Id, row.Body))], ct);
        var said = texts.Where((_, index) => Has(shown[index])).Select(row => row.Thread).ToHashSet();
        return
        [
            .. rows.Where(row =>
                said.Contains(row.Id)
                || (row.ParticipantId is { } person && people.Contains(person))
                || Has(key.OpenTitle(row.Id, row.Title))
            ),
        ];

        bool Has(string text) => ControlRules.Fold(text).Contains(words, StringComparison.Ordinal);
    }
}
