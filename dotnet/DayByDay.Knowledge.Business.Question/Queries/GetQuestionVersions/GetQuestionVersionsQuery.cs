using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Queries.GetQuestionVersions;

internal sealed record GetQuestionVersionsQuery(Guid? QuestionId, int Offset, int Limit)
    : IRequest<QuestionVersionPageDto>;
