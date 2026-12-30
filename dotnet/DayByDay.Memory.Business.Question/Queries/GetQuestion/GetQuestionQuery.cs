using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Queries.GetQuestion;

internal sealed record GetQuestionQuery(Guid Id) : IRequest<QuestionDto>;
