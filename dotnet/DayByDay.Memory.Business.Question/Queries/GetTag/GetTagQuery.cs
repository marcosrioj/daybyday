using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Queries.GetTag;

internal sealed record GetTagQuery(Guid Id) : IRequest<QuestionTagDetailDto>;
