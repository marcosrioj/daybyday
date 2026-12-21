namespace DayByDay.Models.Planning.Dtos.Planner;

public sealed record ImportCountsDto(
    int TaskLists,
    int Tasks,
    int Subtasks,
    int OpenTasks,
    int Events,
    int Series,
    int Exceptions
);
