namespace DayByDay.Operations.Business.Backup.Archive;

// Settings that DayByDay itself owns. Credentials, the Gmail watch cursor and browser preferences stay out.
// Archives saved before version 3 have no settings, and restoring them leaves the current settings alone.
public sealed record BackupSettings(BackupMailSettings Mail, BackupOpenAiSettings OpenAi);

// Settings → Mail: the Pub/Sub names, whether new mail becomes tasks and events, the task list and time zone.
public sealed record BackupMailSettings(
    string? Topic,
    string? Subscription,
    string? ServiceAccount,
    bool TriageEnabled,
    string? TaskListId,
    string Zone
);

// Settings → OpenAI: the connection in use and the model and reasoning level chosen for each connection.
public sealed record BackupOpenAiSettings(
    string Provider,
    string? ChatGptModel,
    string? ChatGptEffort,
    string? PlatformModel,
    string? PlatformEffort
);
