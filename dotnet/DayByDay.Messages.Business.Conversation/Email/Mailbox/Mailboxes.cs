using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Messages.Common.Persistence.Keys;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// Finds the mailboxes of the user a request acts for. A request names the one it means. Without a name there has to be only
// one, because a message from the wrong address cannot be taken back.
internal sealed class Mailboxes(
    IEnumerable<IEmailProvider> providers,
    IEmailCredentials credentials,
    ICurrentUser user,
    TimeProvider clock
)
{
    // It never calls a provider.
    public ConnectedMailbox[] All() =>
        [
            .. providers
                .Select(provider =>
                    credentials.Account(provider.Id) is { } account
                        ? new ConnectedMailbox(
                            MailboxIds.Of(user.UserId, provider.Id, account.Email),
                            provider,
                            account
                        )
                        : null
                )
                .OfType<ConnectedMailbox>(),
        ];

    public ConnectedMailbox? Find(Guid id) => All().SingleOrDefault(mailbox => mailbox.Id == id);

    public ConnectedMailbox Choose(Guid? id)
    {
        var all = All();
        if (id is { } named)
        {
            return all.SingleOrDefault(mailbox => mailbox.Id == named)
                ?? throw new ApiErrorException("message_account_missing", 404);
        }
        return all.Length switch
        {
            0 => throw new ApiErrorException("email_disconnected"),
            1 => all[0],
            _ => throw Several(all),
        };
    }

    // Only the user can choose between their accounts, so the answer names them.
    private static ApiErrorException Several(ConnectedMailbox[] all)
    {
        var choices = all.Select(mailbox =>
            MessageAccounts.Email(mailbox.Id, mailbox.Provider.Id, mailbox.Account.Email)
        );
        return new("message_account_required", 409)
        {
            Details = new Dictionary<string, object?>
            {
                ["field"] = "accountId",
                ["reason"] = "Name the account to use.",
                ["choices"] = choices.ToArray(),
            },
        };
    }

    // Null when the user took the account away, also between two steps of one request.
    public async ValueTask<EmailSession?> Open(Guid id, CancellationToken ct) =>
        Find(id) is { } mailbox ? await Session(mailbox, ct) : null;

    public async ValueTask<EmailSession> Require(Guid? id, CancellationToken ct) =>
        await Session(Choose(id), ct) ?? throw new ApiErrorException("email_disconnected");

    // Drafts, labels, stars, archive, read status and Trash also need permission to manage mail. A service that knows nothing
    // of them says so first, because no permission changes that.
    public async ValueTask<EmailSession> RequireManage<T>(Guid? id, CancellationToken ct)
        where T : class, IEmailProvider
    {
        var session = await Require(id, ct);
        session.Use<T>();
        return session.CanManage ? session : throw new ApiErrorException("email_modify_denied");
    }

    private async ValueTask<EmailSession?> Session(ConnectedMailbox mailbox, CancellationToken ct) =>
        await credentials.GetAccessToken(mailbox.Provider.Id, ct) is { } token
            ? new(mailbox.Id, mailbox.Provider, mailbox.Account.Email, token, mailbox.Account.CanManage)
            : null;

    // The row of a mailbox, which is added with the first thing that DayByDay does there. The caller holds the lock of the
    // user and saves.
    public async Task<MailboxEntry> Row(MessagesDbContext db, ConnectedMailbox mailbox, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var row = await db.Mailboxes.SingleOrDefaultAsync(row => row.Id == mailbox.Id, ct);
        if (row == null)
        {
            row = new()
            {
                Id = mailbox.Id,
                UserId = db.UserScope,
                Provider = mailbox.Provider.Id,
                Address = mailbox.Account.Email.Trim().ToLowerInvariant(),
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
            };
            db.Mailboxes.Add(row);
        }
        else if (row.DisconnectedUtc != null)
        {
            row.DisconnectedUtc = null;
            row.Error = null;
            row.UpdatedUtc = now;
        }
        return row;
    }
}
