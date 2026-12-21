using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Queries.ListTags;

internal sealed record ListTagsQuery(string? Search, int Offset, int Limit, string? Sort = null)
    : IRequest<QuestionTagPageDto>;
