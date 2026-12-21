namespace DayByDay.Models.Planning.Dtos.Overview;

// Allowed uses tasks, events, questions, mail and activity for what the caller may read.
public sealed record ChangesRequestDto(string? Cursor, string[] Allowed);
