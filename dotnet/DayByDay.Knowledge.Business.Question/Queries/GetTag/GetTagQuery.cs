using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Queries.GetTag;

internal sealed record GetTagQuery(Guid Id) : IRequest<QuestionTagDetailDto>;
