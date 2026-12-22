namespace DayByDay.Mail.Business.Message.Abstractions;

// CanManage is true only when the user also allowed managing mail: drafts, labels, stars, archive, read status and
// Trash. Reading and sending never need it.
public sealed record MailAccount(string Email, bool CanManage);

// The mailboxes of the user a request acts for.
public interface IMailCredentials
{
    // The user's account at a provider when it may read and send mail. It never calls the provider.
    MailAccount? Account(string provider);

    ValueTask<string?> GetAccessToken(string provider, CancellationToken ct);
}
