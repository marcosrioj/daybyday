using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;

namespace DayByDay.Mail.Business.Message.Mailbox;

// The mailbox a request works with, and the token to use it.
internal sealed record MailSession(
    IMailProvider Provider,
    string Email,
    string Token,
    bool CanManage = false
);

// Finds the mailbox of the user a request acts for: the first connected provider that may read and send mail.
internal sealed class Mailboxes(IEnumerable<IMailProvider> providers, IMailCredentials credentials)
{
    // It never calls the provider.
    public (IMailProvider Provider, MailAccount Account)? Account()
    {
        foreach (var provider in providers)
        {
            if (credentials.Account(provider.Id) is { } account)
            {
                return (provider, account);
            }
        }
        return null;
    }

    public bool CanWatch => providers.Any(provider => provider.CanWatch);

    public async ValueTask<MailSession?> Find(CancellationToken ct) =>
        Account() is var (provider, account) && await credentials.GetAccessToken(provider.Id, ct) is { } token
            ? new MailSession(provider, account.Email, token, account.CanManage)
            : null;

    public async ValueTask<MailSession> Require(CancellationToken ct) =>
        await Find(ct) ?? throw new ApiErrorException("mail_disconnected");

    // Drafts, labels, stars, archive, read status and Trash also need permission to manage mail.
    public async ValueTask<MailSession> RequireManage(CancellationToken ct)
    {
        var session = await Require(ct);
        return session.CanManage ? session : throw new ApiErrorException("mail_modify_denied");
    }
}
