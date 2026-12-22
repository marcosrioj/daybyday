namespace DayByDay.Models.Mail.Dtos.Mail;

// Provider and Email name the connected mailbox. PushConfigured says whether an admin set up new mail notifications.
// CanModify reports whether the user also allowed managing mail: drafts, labels and Trash.
// LastChecked counts every reviewed message: those skipped by the filters before OpenAI, those the model
// ignored, those it created a record from and those that failed.
public sealed record MailStatusDto(
    bool Connected,
    string? Provider,
    string? Email,
    bool PushConfigured,
    bool Watching,
    DateTimeOffset? WatchExpiresUtc,
    bool TriageEnabled,
    string? TaskListId,
    string Zone,
    DateTimeOffset? LastSyncUtc,
    int LastChecked,
    int LastSkipped,
    int LastIgnored,
    int LastCreated,
    int LastFailed,
    string? LastError,
    MailFailureDto[] Failures,
    bool CanModify = false
);
