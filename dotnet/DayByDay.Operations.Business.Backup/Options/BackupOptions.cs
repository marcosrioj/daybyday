namespace DayByDay.Operations.Business.Backup.Options;

public sealed class BackupOptions
{
    public string Path { get; set; } = "/backups";
    public int Hours { get; set; } = 6;
}
