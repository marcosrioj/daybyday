namespace DayByDay.Models.Operations.Dtos.Backup;

public sealed record BackupReportDto(string Path, int Hours, IReadOnlyList<BackupEntryDto> Items);
