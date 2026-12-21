namespace DayByDay.Models.Planning.Dtos.Planner;

// Restored lists each record the undo returned to its earlier state. Operation groups the new history steps.
public sealed record UndoResultDto(string Operation, string[] Restored);
