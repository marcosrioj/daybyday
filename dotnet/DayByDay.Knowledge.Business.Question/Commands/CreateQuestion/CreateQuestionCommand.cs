using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;

internal sealed record CreateQuestionCommand(QuestionCreateRequestDto Request, string Source)
    : IRequest<Guid>;
