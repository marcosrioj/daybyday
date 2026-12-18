using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Common.Persistence.Entities;

namespace DayByDay.Knowledge.Business.Question.Projections;

// Capture values before EF replaces or removes any tag links.
internal sealed record QuestionFields(string Question, string? Answer, string[] Tags)
{
    public static QuestionFields Capture(QuestionEntry entry) =>
        new(
            entry.Question,
            entry.Answer,
            entry.QuestionTags.OrderBy(link => link.Position).Select(link => link.Tag.Name).ToArray()
        );

    public FieldChange[] ChangesTo(QuestionFields? next) =>
        [
            new("Question", Question, next?.Question),
            new("Answer", Answer, next?.Answer),
            new("Tags", TagList(Tags), TagList(next?.Tags)),
        ];

    private static string? TagList(string[]? tags) =>
        tags is { Length: > 0 } ? string.Join(", ", tags) : null;
}
