namespace DayByDay.Security.Common.Domain;

// The private machine directory is mounted read-only in the app and excluded from database backups.
public sealed class GoogleCalendarGrant
{
    public const string FileName = "google-calendar";
    public const string Purpose = "google-calendar/primary/v1";
    public const string Scope = "https://www.googleapis.com/auth/calendar.events.owned";
    public const string TasksScope = "https://www.googleapis.com/auth/tasks";

    public required string ClientId { get; init; }
    public required string ClientSecret { get; init; }
    public required string RefreshToken { get; init; }
}
