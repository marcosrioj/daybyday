namespace DayByDay.Operations.Business.Backup.Abstractions;

public sealed record BackupDownload(Stream Content, string FileName);
