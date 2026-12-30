using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Commands.UpdateQuestion;

internal sealed record UpdateQuestionCommand(Guid Id, QuestionUpdateRequestDto Request, string Source)
    : IRequest<bool>;
