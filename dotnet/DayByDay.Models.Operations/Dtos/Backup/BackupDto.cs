namespace DayByDay.Models.Operations.Dtos.Backup;

// HasSettings is false for archives saved before version 3. Restoring them keeps the current settings.
public sealed record BackupDto(
    Guid Id,
    DateTimeOffset CreatedUtc,
    DateTimeOffset SavedUtc,
    long SizeBytes,
    string Source,
    int Questions,
    int Tags,
    int Activity,
    bool HasSettings = false
);
