namespace DayByDay.Models.Mail.Dtos.Mail;

// CanModify reports whether the owner also allowed Gmail management for drafts, labels and Trash.
// LastChecked counts every reviewed message: those skipped by the filters before OpenAI, those the model
// ignored, those it created a record from and those that failed.
public sealed record MailStatusDto(
    bool Connected,
    string? Email,
    bool PushConfigured,
    string? PushEndpoint,
    string? Topic,
    string? Subscription,
    string? ServiceAccount,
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
