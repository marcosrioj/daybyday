using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.UndoQuestionChange;

// Reverses the latest operation, or the latest one of a question, or a named one.
internal sealed record UndoQuestionChangeCommand(Guid? QuestionId, Guid? OperationId)
    : IRequest<QuestionUndoResultDto>;
