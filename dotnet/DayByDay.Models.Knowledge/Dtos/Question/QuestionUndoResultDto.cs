namespace DayByDay.Models.Knowledge.Dtos.Question;

// Restored lists each question the undo returned to its earlier state. Operation groups the new history steps.
public sealed record QuestionUndoResultDto(Guid Operation, Guid[] Restored);
