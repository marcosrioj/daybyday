using DayByDay.Models.Knowledge.Dtos.Question;

namespace DayByDay.Knowledge.Business.Question.Abstractions;

public interface IQuestionHistoryService
{
    Task<QuestionVersionPageDto> Versions(Guid? questionId, int offset, int limit, CancellationToken ct);

    // Reverses the latest operation, optionally one question's or a named operation. A batch undoes as a whole.
    Task<QuestionUndoResultDto> Undo(Guid? questionId, Guid? operationId, CancellationToken ct);
}
