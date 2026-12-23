using System.Text.Json.Serialization;

namespace DayByDay.Operations.Business.Backup.Archive;

// The user's settings that DayByDay itself owns. Credentials, connected accounts, the mailbox position and browser
// preferences stay out, and so does the answer about the central memory, which belongs to one connection.
// Files from before the rules for assistants do not have them. They are left out again when they are missing, so the
// checksum of such a file still matches, and restoring it leaves the current rules as they are.
public sealed record BackupSettings(
    BackupMailSettings Mail,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        BackupAssistantSettings? Assistants = null
);

// Whether new mail becomes tasks and events, the task list and the time zone.
public sealed record BackupMailSettings(bool TriageEnabled, string? TaskListId, string Zone);

// The user's rules for their assistants, and after how many days they are asked about the central memory again.
public sealed record BackupAssistantSettings(string Rules, int AskDays);
