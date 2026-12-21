using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Queries.ListQuestions;

internal sealed class ListQuestionsQueryHandler(KnowledgeDbContext db)
    : IRequestHandler<ListQuestionsQuery, QuestionPageDto>
{
    public async Task<QuestionPageDto> Handle(ListQuestionsQuery query, CancellationToken ct)
    {
        var page = await Build(query).ToArrayAsync(ct);
        return page.Length > query.Limit ? new(page[..^1], true) : new(page, false);
    }

    internal IQueryable<QuestionDto> Build(ListQuestionsQuery query)
    {
        var search = QuestionRules.Search(query.Search, 100, query.Offset, query.Limit);
        QuestionRules.UpdatedRange(query.UpdatedFrom, query.UpdatedBefore);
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
            var pattern = LiteralPattern(search);
            rows = rows.Where(row =>
                EF.Functions.ILike(EF.Functions.Collate(row.Question, collation), pattern, "!")
                || (
                    row.Answer != null
                    && EF.Functions.ILike(EF.Functions.Collate(row.Answer, collation), pattern, "!")
                )
            );
        }

        return rows.OrderByDescending(row => row.UpdatedUtc)
            .ThenByDescending(row => row.Id)
            .Skip(query.Offset)
            .Take(query.Limit + 1)
            .Project();
    }

    internal static string LiteralPattern(string search) =>
        "%" + search.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
}
