using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Queries.ListQuestions;

internal sealed record ListQuestionsQuery(
    string? Search,
    string? Tag,
    bool Unanswered,
    int Offset,
    int Limit,
    Guid? TagId = null,
    DateTimeOffset? UpdatedFrom = null,
    DateTimeOffset? UpdatedBefore = null,
    string? Sort = null,
    bool IgnoreAccents = false
) : IRequest<QuestionPageDto>;
