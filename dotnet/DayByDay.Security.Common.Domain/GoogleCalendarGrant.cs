namespace DayByDay.Security.Common.Domain;

// This private token file lives outside the web root and the read-only app configuration.
public sealed class GoogleCalendarGrant
{
    public const string FileName = "google-refresh.json";
    public const string Scope = "https://www.googleapis.com/auth/calendar.events.owned";
    public const string TasksScope = "https://www.googleapis.com/auth/tasks";
    public required string Email { get; init; }
    public required string Subject { get; init; }
    public required string ClientId { get; init; }
    public required string RefreshToken { get; init; }
}
