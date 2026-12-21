using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Queries.ListQuestions;

internal sealed class ListQuestionsQueryHandler(KnowledgeDbContext db)
    : IRequestHandler<ListQuestionsQuery, QuestionPageDto>
{
    public async Task<QuestionPageDto> Handle(ListQuestionsQuery query, CancellationToken ct)
    {
        // Count the filtered rows first so an offset past the end still reports the real total.
        var total = await Filter(query).CountAsync(ct);
        var items = total > query.Offset ? await Build(query).ToArrayAsync(ct) : [];
        return new(items, query.Offset + items.Length < total, total);
    }

    internal IQueryable<QuestionDto> Build(ListQuestionsQuery query) =>
        Order(Filter(query), query.Sort).Skip(query.Offset).Take(query.Limit).Project();

    internal IQueryable<QuestionEntry> Filter(ListQuestionsQuery query)
    {
        var search = QuestionRules.Search(query.Search, 100, query.Offset, query.Limit);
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
        if (search != null)
        {
            // Use Unicode case matching even on a database initialized with the C locale.
            const string collation = "pg_unicode_fast";
            if (query.IgnoreAccents)
            {
                // Fold the text in the database the same way as the term, so "reuniao" finds "Reunião".
                var term = LiteralPattern(AccentFolding.Fold(search));
                rows = rows.Where(row =>
                    EF.Functions.ILike(
                        EF.Functions.Collate(
                            KnowledgeDbContext.Translate(row.Question, AccentFolding.From, AccentFolding.To),
                            collation
                        ),
                        term,
                        "!"
                    )
                    || (
                        row.Answer != null
                        && EF.Functions.ILike(
                            EF.Functions.Collate(
                                KnowledgeDbContext.Translate(
                                    row.Answer,
                                    AccentFolding.From,
                                    AccentFolding.To
                                ),
                                collation
                            ),
                            term,
                            "!"
                        )
                    )
                );
                return rows;
            }
            var pattern = LiteralPattern(search);
            rows = rows.Where(row =>
                EF.Functions.ILike(EF.Functions.Collate(row.Question, collation), pattern, "!")
                || (
                    row.Answer != null
                    && EF.Functions.ILike(EF.Functions.Collate(row.Answer, collation), pattern, "!")
                )
            );
        }
        return rows;
    }

    // Every order ends with the newest update and the ID so pages never repeat or skip a row.
    private static IOrderedQueryable<QuestionEntry> Order(IQueryable<QuestionEntry> rows, string? sort) =>
        sort switch
        {
            QuestionRules.SortName => rows.OrderBy(row =>
                    EF.Functions.Collate(row.Question.ToLower(), "pg_unicode_fast")
                )
                .ThenByDescending(row => row.UpdatedUtc)
                .ThenByDescending(row => row.Id),
            QuestionRules.SortUnanswered => rows.OrderByDescending(row => row.Answer == null)
                .ThenByDescending(row => row.UpdatedUtc)
                .ThenByDescending(row => row.Id),
            _ => rows.OrderByDescending(row => row.UpdatedUtc).ThenByDescending(row => row.Id),
        };

    internal static string LiteralPattern(string search) =>
        "%" + search.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
}
