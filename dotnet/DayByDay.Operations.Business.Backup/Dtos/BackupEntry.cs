namespace DayByDay.Operations;

public sealed record BackupEntry(Guid Id, DateTime RequestedUtc, string Status, DateTime? CompletedUtc, long? SizeBytes, string? Error);
