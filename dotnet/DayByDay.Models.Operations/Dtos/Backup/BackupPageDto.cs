namespace DayByDay.Models.Operations.Dtos.Backup;

public sealed record BackupPageDto(BackupDto[] Items, bool HasMore, int Total);
