using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.UpdateQuestion;

internal sealed record UpdateQuestionCommand(Guid Id, QuestionUpdateRequestDto Request, string Source)
    : IRequest<bool>;
