using DayByDay.Models.Memory.Dtos.Question;
using MediatR;

namespace DayByDay.Memory.Business.Question.Commands.UndoQuestionChange;

// Reverses the latest operation, or the latest one of a question, or a named one.
internal sealed record UndoQuestionChangeCommand(Guid? QuestionId, Guid? OperationId)
    : IRequest<QuestionUndoResultDto>;
