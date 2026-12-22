namespace DayByDay.Common.Infrastructure.Telemetry;

// Private activity data of one user. Never put change values on diagnostic traces or metrics.
public interface IChangeLog
{
    Task Record(string action, string target, params FieldChange[] changes);

    async Task RecordMany(string action, IEnumerable<string> targets, params FieldChange[] changes)
    {
        foreach (var target in targets)
        {
            await Record(action, target, changes);
        }
    }
}

public sealed record FieldChange(string Field, string? Before, string? After);
