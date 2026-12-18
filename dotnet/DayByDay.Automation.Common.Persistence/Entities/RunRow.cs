namespace DayByDay.Automation.Common.Persistence.Entities;

public sealed class RunRow
{
    public Guid Id
    {
        get; init;
    }
    public Guid RoutineId
    {
        get; init;
    }
    public DateTimeOffset ScheduledUtc
    {
        get; init;
    }
    public DateTimeOffset? FinishedUtc
    {
        get; set;
    }
    public required string Status
    {
        get; set;
    }
    public required byte[] Ticket
    {
        get; set;
    }
    public byte[]? Result
    {
        get; set;
    }
}
