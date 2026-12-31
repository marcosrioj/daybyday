using System.Text.Json.Serialization;

namespace DayByDay.Operations.Business.Backup.Archive;

// The user's settings that DayByDay itself owns. Credentials, connected accounts, the mailbox position and browser
// preferences stay out, and so do two answers of the user: the one about the central memory, which belongs to one connection,
// and the one that lets OpenAI read the messages of an account.
// Older files have Mail in place of Messages, and those from before the rules for assistants do not have Assistants. What is
// missing is left out again, so the checksum of such a file still matches, and restoring it leaves the current rules as they
// are.
public sealed record BackupSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BackupMailSettings? Mail = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        BackupAssistantSettings? Assistants = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        BackupMessageChoice[]? Messages = null
);

// Only in files from before text messages and email had one place: whether new mail became tasks and events, the task list and
// the time zone.
public sealed record BackupMailSettings(bool TriageEnabled, string? TaskListId, string Zone);

// The user's rules for their assistants, and after how many days they are asked about the central memory again.
public sealed record BackupAssistantSettings(string Rules, int AskDays);

// What OpenAI may do in one scope: with all messages when Channel is empty, with one channel, or with the mailbox that
// Provider and Address name. Null follows the wider scope.
public sealed record BackupMessageChoice(
    string Channel,
    string? Provider,
    string? Address,
    bool Paused,
    bool? Replies,
    bool? Matching,
    bool? Confirmations,
    bool? Actions,
    bool? Relay,
    bool? Sorting,
    string? Creation,
    bool? Linking,
    bool? Suggestions,
    bool? Notices,
    string? TaskListId,
    string? Zone,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? UnlinkedKeepDays = null
);
