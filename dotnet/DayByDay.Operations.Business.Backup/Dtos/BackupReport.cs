namespace DayByDay.Operations;

public sealed record BackupReport(string Path, int Hours, List<BackupEntry> Items);
