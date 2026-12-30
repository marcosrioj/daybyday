namespace DayByDay.Models.Planning.Dtos.Overview;

// Types and Allowed use tasks, events, questions and email. Allowed holds what the caller may read.
public sealed record SearchEverythingRequestDto(
    string Query,
    string[]? Types,
    string[] Allowed,
    int Limit = 10,
    string? Zone = null,
    DateOnly? From = null
);
