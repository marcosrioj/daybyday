namespace DayByDay.Common.Infrastructure.Telemetry;

// Owner-only activity data. Never put change values on diagnostic traces or metrics.
public interface IChangeLog
{
    Task Record(string action, string target, params FieldChange[] changes);
}

public sealed record FieldChange(string Field, string? Before, string? After);
