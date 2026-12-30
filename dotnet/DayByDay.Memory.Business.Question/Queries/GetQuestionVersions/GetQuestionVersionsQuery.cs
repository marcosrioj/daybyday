using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Queries.GetQuestionVersions;

internal sealed record GetQuestionVersionsQuery(Guid? QuestionId, int Offset, int Limit)
    : IRequest<QuestionVersionPageDto>;
