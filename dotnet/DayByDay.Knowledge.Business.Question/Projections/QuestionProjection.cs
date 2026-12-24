using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Knowledge.Business.Question.Projections;

internal static class QuestionProjection
{
    // The rows as the database holds them. Open makes each one readable.
    public static IQueryable<QuestionDto> Project(
        this IQueryable<QuestionEntry> rows,
        bool includeTagIds = false
    ) =>
        rows.Select(row => new QuestionDto(
            row.Id,
            row.Question,
            row.Answer,
            row.QuestionTags.OrderBy(link => link.Position).Select(link => link.Tag.Name).ToArray(),
            row.Version,
            row.CreatedUtc,
            row.UpdatedUtc,
            row.Source,
            includeTagIds
                ? row.QuestionTags.OrderBy(link => link.Position).Select(link => link.TagId).ToArray()
                : null,
            row.Agent
        ));

    public static QuestionDto Open(this QuestionDto row, UserKey? key) =>
        row with
        {
            Question = key.OpenQuestion(row.Id, row.Question),
            Answer = key.OpenAnswer(row.Id, row.Answer),
        };
}
