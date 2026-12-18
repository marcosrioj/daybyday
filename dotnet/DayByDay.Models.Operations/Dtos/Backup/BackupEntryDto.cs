namespace DayByDay.Models.Operations.Dtos.Backup;

public sealed record BackupEntryDto(
    Guid Id,
    DateTime RequestedUtc,
    string Status,
    DateTime? CompletedUtc,
    long? SizeBytes,
    string? Error
);
