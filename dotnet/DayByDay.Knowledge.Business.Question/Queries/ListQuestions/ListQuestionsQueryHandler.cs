using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Queries.ListQuestions;

// The database filters by tag, date and state and pages by date. It holds the text encrypted, so a search and the order
// by name open the filtered rows of this user here, and only the page that is asked for is read whole.
internal sealed class ListQuestionsQueryHandler(KnowledgeDbContext db, IUserKeys keys)
    : IRequestHandler<ListQuestionsQuery, QuestionPageDto>
{
    public async Task<QuestionPageDto> Handle(ListQuestionsQuery query, CancellationToken ct)
    {
        var term = QuestionRules.Search(query.Search, 100, query.Offset, query.Limit);
        var rows = Filter(query);
        var key = await keys.Get(db.UserScope, ct);
        if (term != null || query.Sort == QuestionRules.SortName)
        {
            var search = term == null ? null : new QuestionSearch(term, query.IgnoreAccents);
            var found = await Find(Order(rows, query.Sort), search, key, ct);
            if (query.Sort == QuestionRules.SortName)
            {
                // The rows arrive with the newest update first, and a stable order keeps that for equal names.
                found = [.. found.OrderBy(row => row.Question.ToLowerInvariant(), StringComparer.Ordinal)];
            }
            var page = found.Skip(query.Offset).Take(query.Limit).Select(row => row.Id).ToArray();
            return Page(query, await Read(page, key, ct), found.Length);
        }
        // Count the filtered rows first so an offset past the end still reports the real total.
        var total = await rows.CountAsync(ct);
        var items =
            total > query.Offset
                ? await Order(rows, query.Sort)
                    .Skip(query.Offset)
                    .Take(query.Limit)
                    .Project()
                    .ToArrayAsync(ct)
                : [];
        return Page(query, [.. items.Select(row => row.Open(key))], total);
    }

    private static QuestionPageDto Page(ListQuestionsQuery query, QuestionDto[] items, int total) =>
        new(items, query.Offset + items.Length < total, total);

    // The ID and the readable question of each row that has the term, in the order of the rows.
    private static async Task<(Guid Id, string Question)[]> Find(
        IQueryable<QuestionEntry> rows,
        QuestionSearch? search,
        UserKey? key,
        CancellationToken ct
    )
    {
        var found = new List<(Guid, string)>();
        // An order by name reads no answer.
        var texts = rows.Select(row => new
        {
            row.Id,
            row.Question,
            Answer = search == null ? null : row.Answer,
        });
        await foreach (var row in texts.AsAsyncEnumerable().WithCancellation(ct))
        {
            var question = key.OpenQuestion(row.Id, row.Question);
            if (search == null || search.Finds(question) || search.Finds(key.OpenAnswer(row.Id, row.Answer)))
            {
                found.Add((row.Id, question));
            }
        }
        return [.. found];
    }

    private async Task<QuestionDto[]> Read(Guid[] page, UserKey? key, CancellationToken ct)
    {
        if (page.Length == 0)
        {
            return [];
        }
        var rows = await db
            .Questions.AsNoTracking()
            .Where(row => page.Contains(row.Id))
            .Project()
            .ToDictionaryAsync(row => row.Id, ct);
        return [.. page.Where(rows.ContainsKey).Select(id => rows[id].Open(key))];
    }

    internal IQueryable<QuestionEntry> Filter(ListQuestionsQuery query)
    {
        QuestionRules.UpdatedRange(query.UpdatedFrom, query.UpdatedBefore);
        QuestionRules.QuestionSort(query.Sort);
        var rows = db.Questions.AsNoTracking();
        if (query.Unanswered)
        {
            rows = rows.Where(row => row.Answer == null);
        }
        if (query.UpdatedFrom is DateTimeOffset from)
        {
            var start = from.ToUniversalTime();
            rows = rows.Where(row => row.UpdatedUtc >= start);
        }
        if (query.UpdatedBefore is DateTimeOffset before)
        {
            var end = before.ToUniversalTime();
            rows = rows.Where(row => row.UpdatedUtc < end);
        }
        if (query.TagId is Guid id)
        {
            rows = rows.Where(row => row.QuestionTags.Any(link => link.TagId == id));
        }
        if (query.Tag != null)
        {
            var tag = QuestionRules.Tag(query.Tag, "invalid_question_filter");
            rows = rows.Where(row => row.QuestionTags.Any(link => link.Tag.Name == tag));
        }
        return rows;
    }

    // Every order ends with the newest update and the ID so pages never repeat or skip a row.
    internal static IOrderedQueryable<QuestionEntry> Order(IQueryable<QuestionEntry> rows, string? sort) =>
        sort == QuestionRules.SortUnanswered
            ? rows.OrderByDescending(row => row.Answer == null)
                .ThenByDescending(row => row.UpdatedUtc)
                .ThenByDescending(row => row.Id)
            : rows.OrderByDescending(row => row.UpdatedUtc).ThenByDescending(row => row.Id);
}
