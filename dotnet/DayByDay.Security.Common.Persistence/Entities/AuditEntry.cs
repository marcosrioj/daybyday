namespace DayByDay.Security.Common.Persistence.Entities;

public sealed class AuditEntry
{
    public Guid Id
    {
        get; set;
    }
    public DateTimeOffset? OccurredUtc
    {
        get; set;
    }
    public required string Scope
    {
        get; set;
    }
    public required string Outcome
    {
        get; set;
    }
    public Guid Correlation
    {
        get; set;
    }
}
