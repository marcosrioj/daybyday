namespace DayByDay.Operations.Common.Persistence.Entities;

public sealed class BackupRequest
{
    public Guid Id
    {
        get; set;
    }
    public DateTimeOffset RequestedUtc
    {
        get; set;
    }
    public string Status { get; set; } = "queued";
    public DateTimeOffset? CompletedUtc
    {
        get; set;
    }
    public long? SizeBytes
    {
        get; set;
    }
    public string? Error
    {
        get; set;
    }
}
