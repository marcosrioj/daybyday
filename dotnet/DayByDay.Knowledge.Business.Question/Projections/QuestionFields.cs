using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.Persistence;

namespace DayByDay.Knowledge.Business.Question.Projections;

// The fields that the activity compares.
internal sealed record QuestionFields(string Question, string? Answer, string[] Tags)
{
    public static QuestionFields Of(QuestionSnapshot state) => new(state.Question, state.Answer, state.Tags);

    public FieldChange[] ChangesTo(QuestionFields? next) =>
        [
            new("Question", Question, next?.Question),
            new("Answer", Answer, next?.Answer),
            new("Tags", TagList(Tags), TagList(next?.Tags)),
        ];

    private static string? TagList(string[]? tags) =>
        tags is { Length: > 0 } ? string.Join(", ", tags) : null;
}
