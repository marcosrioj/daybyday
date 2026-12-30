namespace DayByDay.Models.Planning.Dtos.Overview;

// Compact on purpose: no descriptions or answers. A task with a due date and a deadline on today appears
// in both lists. A section the caller may not read is empty (Questions and Email are null) and named in Skipped.
// Assistant is null for the browser.
public sealed record TodayContextDto(
    DateTimeOffset GeneratedUtc,
    DateOnly Date,
    string Zone,
    TodayTaskDto[] OverdueTasks,
    int OverdueTotal,
    TodayTaskDto[] TodayTasks,
    TodayTaskDto[] DeadlineTasks,
    TodayEventDto[] Events,
    TodayQuestionsDto? Questions,
    TodayEmailDto? Email,
    string[] Skipped,
    TodayAssistantDto? Assistant = null
);
