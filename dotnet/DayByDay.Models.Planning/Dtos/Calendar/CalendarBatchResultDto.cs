using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Models.Planning.Dtos.Calendar;

// One result per submitted item, in the same order.
public sealed record CalendarBatchResultDto(int Index, string? Id, bool Ok, TaskBatchErrorDto? Error = null);
