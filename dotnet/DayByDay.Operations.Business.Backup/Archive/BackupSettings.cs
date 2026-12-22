namespace DayByDay.Operations.Business.Backup.Archive;

// The user's settings that DayByDay itself owns. Credentials, connected accounts, the mailbox position and browser
// preferences stay out.
public sealed record BackupSettings(BackupMailSettings Mail);

// Whether new mail becomes tasks and events, the task list and the time zone.
public sealed record BackupMailSettings(bool TriageEnabled, string? TaskListId, string Zone);
