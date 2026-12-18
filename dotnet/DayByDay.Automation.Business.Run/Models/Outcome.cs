using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Automation.Business.Run.Models;

internal sealed record Outcome(string Summary, TaskItemUpdateRequestDto[] Changes, DateTimeOffset ExpiresUtc);
