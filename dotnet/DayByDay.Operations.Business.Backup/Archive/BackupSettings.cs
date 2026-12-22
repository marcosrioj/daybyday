using System.Text.Json.Serialization;

namespace DayByDay.Operations.Business.Backup.Archive;

// Settings that DayByDay itself owns. Credentials, the Gmail watch cursor and browser preferences stay out.
// Archives saved before version 3 have no settings, and restoring them leaves the current settings alone.
// OpenAI is not part of the archive any more: the host chooses the key and model. Archives saved while it was part of
// the settings still open and their OpenAI section is ignored. New archives leave it out.
public sealed record BackupSettings(
    BackupMailSettings Mail,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        BackupLegacyOpenAiSettings? OpenAi = null
);

// Settings → Mail: the Pub/Sub names, whether new mail becomes tasks and events, the task list and time zone.
public sealed record BackupMailSettings(
    string? Topic,
    string? Subscription,
    string? ServiceAccount,
    bool TriageEnabled,
    string? TaskListId,
    string Zone
);

// The OpenAI section that earlier archives carry. It is read and ignored.
public sealed record BackupLegacyOpenAiSettings(
    string Provider,
    string? ChatGptModel,
    string? ChatGptEffort,
    string? PlatformModel,
    string? PlatformEffort
);
