namespace DayByDay.Security.Common.Domain;

// What a connected account may be used for. Every provider maps its own permissions to these.
public static class Capabilities
{
    // Two-way sync of tasks and of the calendar.
    public const string Tasks = "tasks";
    public const string Calendar = "calendar";

    // Reading and sending mail.
    public const string Mail = "mail";

    // Drafts, labels, stars, archive, read status and Trash. Never permanent deletion.
    public const string MailManage = "mail_manage";
}

// A user's account at one provider, with the refresh token the user granted. It is stored sealed in the database and
// never leaves the host. Subject is the provider's stable ID of the account.
public sealed record IntegrationGrant(
    string Provider,
    string Subject,
    string Email,
    string ClientId,
    string RefreshToken,
    string[] Capabilities
)
{
    public bool Allows(string capability) => Capabilities.Contains(capability);
}
