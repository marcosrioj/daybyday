using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.UndoQuestionChange;

// Returns "operation|id,id": the new operation and the questions restored.
internal sealed record UndoQuestionChangeCommand(Guid? QuestionId, Guid? OperationId) : IRequest<string>;
