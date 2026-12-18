using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Queries.GetQuestion;

internal sealed record GetQuestionQuery(Guid Id) : IRequest<QuestionDto>;
