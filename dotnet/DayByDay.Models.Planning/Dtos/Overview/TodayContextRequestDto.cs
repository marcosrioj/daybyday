namespace DayByDay.Models.Planning.Dtos.Overview;

// Allowed uses tasks, events, questions and email for what the caller may read. Assistant is what an MCP call is told about
// itself, which the answer returns as it is.
public sealed record TodayContextRequestDto(
    string Zone,
    DateOnly? Date,
    string[] Allowed,
    TodayAssistantDto? Assistant = null
);
