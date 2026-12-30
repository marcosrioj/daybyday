using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Commands.CreateQuestion;

internal sealed record CreateQuestionCommand(QuestionCreateRequestDto Request, string Source)
    : IRequest<Guid>;
