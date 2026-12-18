using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Models.Knowledge.Dtos.Question;

namespace DayByDay.Knowledge.Business.Question.Queries;

internal static class QuestionQueries
{
    public static IQueryable<QuestionDto> Project(this IQueryable<QuestionEntry> rows) =>
        rows.Select(row => new QuestionDto(
            row.Id,
            row.Question,
            row.Answer,
            row.QuestionTags.OrderBy(link => link.Position).Select(link => link.Tag.Name).ToArray(),
            row.Version,
            row.CreatedUtc,
            row.UpdatedUtc,
            row.Source
        ));

    public static string? Search(string? value, int maximumLength, int offset, int limit)
    {
        var text = value?.Trim();
        if (
            offset < 0
            || limit is < 1 or > 100
            || text?.Length > maximumLength
            || text?.Contains('\0') == true
        )
        {
            throw new ApiErrorException("invalid_question_filter");
        }
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
