using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Queries.ListTags;

internal sealed record ListTagsQuery(string? Search, int Offset, int Limit, string? Sort = null)
    : IRequest<QuestionTagPageDto>;
