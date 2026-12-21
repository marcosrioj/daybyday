using DayByDay.Models.Knowledge.Dtos.Question;

namespace DayByDay.Knowledge.Business.Question.Abstractions;

// Partial edits. A field the caller leaves out is unchanged, and a null answer reopens the question.
public interface IQuestionPatchService
{
    Task<bool> Patch(Guid id, QuestionPatchDto patch, string source, CancellationToken ct);
}
