namespace DayByDay.Automation.Common.Persistence.Entities;

public sealed class RoutineRow
{
    public Guid Id { get; init; }
    public int Version { get; set; }
    public required string Definition { get; set; }
}
