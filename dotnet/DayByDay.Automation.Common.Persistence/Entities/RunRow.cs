namespace DayByDay.Automation.Common.Persistence.Entities;

public sealed class RunRow
{
    public Guid Id { get; init; }
    public Guid RoutineId { get; init; }
    public DateTimeOffset ScheduledUtc { get; init; }
    public DateTimeOffset? FinishedUtc { get; set; }
    public required string Status { get; set; }
    public required string Ticket { get; set; }
    public string? Result { get; set; }
}
