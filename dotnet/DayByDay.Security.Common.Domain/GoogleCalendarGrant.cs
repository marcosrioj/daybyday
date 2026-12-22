using System.Text.Json.Serialization;

namespace DayByDay.Security.Common.Domain;

// A user's Google grant. It is stored sealed in the database and never leaves the host.
public sealed class GoogleCalendarGrant
{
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

    // The owner's optional read-only schedule grant, given to the separate schedule client. Only the owner has one.
    public GoogleScheduleGrant? Schedule { get; init; }

    [JsonIgnore]
    public bool AllowsMail =>
        Scopes != null && Scopes.Contains(MailSendScope) && Scopes.Contains(MailReadScope);

    // Managing mail is a separate choice on the consent page. Grants without it keep reading and sending.
    [JsonIgnore]
    public bool AllowsMailModify => AllowsMail && Scopes!.Contains(MailModifyScope);
}

// The refresh token that the schedule client received. It belongs to the same Google account as the grant that holds it.
public sealed record GoogleScheduleGrant(string ClientId, string RefreshToken);
