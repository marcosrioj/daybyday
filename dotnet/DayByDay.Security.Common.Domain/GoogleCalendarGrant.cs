using System.Text.Json.Serialization;

namespace DayByDay.Security.Common.Domain;

// This private token file lives outside the web root and the read-only app configuration.
public sealed class GoogleCalendarGrant
{
    public const string FileName = "google-refresh.json";
    public const string Scope = "https://www.googleapis.com/auth/calendar.events.owned";
    public const string TasksScope = "https://www.googleapis.com/auth/tasks";
    public const string MailSendScope = "https://www.googleapis.com/auth/gmail.send";
    public const string MailReadScope = "https://www.googleapis.com/auth/gmail.readonly";

    // Drafts, labels, stars, archive, read status and Trash. It cannot permanently delete mail.
    public const string MailModifyScope = "https://www.googleapis.com/auth/gmail.modify";
    public required string Email { get; init; }
    public required string Subject { get; init; }
    public required string ClientId { get; init; }
    public required string RefreshToken { get; init; }

    // Granted scopes. Grants saved before Gmail support have none recorded and no Gmail access.
    public string[]? Scopes { get; init; }

    [JsonIgnore]
    public bool AllowsMail =>
        Scopes != null && Scopes.Contains(MailSendScope) && Scopes.Contains(MailReadScope);

    // Managing mail is a separate choice on the consent page. Grants without it keep reading and sending.
    [JsonIgnore]
    public bool AllowsMailModify => AllowsMail && Scopes!.Contains(MailModifyScope);
}
