namespace DayByDay.Models.Mail.Dtos.Mail;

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
    int LastCreated,
    int LastFailed,
    string? LastError,
    MailFailureDto[] Failures
);
