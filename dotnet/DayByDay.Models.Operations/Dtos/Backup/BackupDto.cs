namespace DayByDay.Models.Operations.Dtos.Backup;

public sealed record BackupDto(
    Guid Id,
    DateTimeOffset CreatedUtc,
    DateTimeOffset SavedUtc,
    long SizeBytes,
    string Source,
    int Questions,
    int Tags,
    int Routines,
    int Runs,
    int Activity
);
