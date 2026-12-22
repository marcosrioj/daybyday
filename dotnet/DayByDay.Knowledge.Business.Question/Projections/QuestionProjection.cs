using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Models.Knowledge.Dtos.Question;

namespace DayByDay.Knowledge.Business.Question.Projections;

internal static class QuestionProjection
{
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
}
