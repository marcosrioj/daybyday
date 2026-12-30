namespace DayByDay.Models.Planning.Dtos.Overview;

// Allowed uses tasks, events, questions, email and activity for what the caller may read.
public sealed record ChangesRequestDto(string? Cursor, string[] Allowed);
