namespace DayByDay.Messages.Business.Conversation.Email.Abstractions;

// CanManage is true only when the user also allowed managing mail: drafts, labels, stars, archive, read status and
// Trash. Reading and sending never need it.
public sealed record EmailAccount(string Email, bool CanManage);

// The mailboxes of the user a request acts for.
public interface IEmailCredentials
{
    // The user's account at a provider when it may read and send mail. It never calls the provider.
    EmailAccount? Account(string provider);

    ValueTask<string?> GetAccessToken(string provider, CancellationToken ct);
}
