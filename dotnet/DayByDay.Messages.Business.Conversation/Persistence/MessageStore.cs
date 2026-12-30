using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// What the handlers of one user share, whatever the channel: the rows of that user, their key and who a limit counts.
internal class MessageStore(
    IDbContextFactory<MessagesDbContext> factory,
    ICurrentUser user,
    IUserKeys keys,
    ILookupDigest digest
)
{
    public Guid UserId => user.UserId;

    // The way in which the user does something now, for the rows that keep it.
    public string Source => user.Source ?? (user.Agent == null ? "web" : "mcp");

    // The user looks at it themselves, in the web app.
    public bool ForUser => Source == "web";

    // The assistant that acts for the user, or null.
    public string? Agent => user.Agent;

    // Who a limit of this user counts.
    public string Subject => MessageDigests.Subject(digest, user.UserId.ToString("N"));

    public async Task<MessagesDbContext> Open(CancellationToken ct)
    {
        var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = user.UserId;
        return db;
    }

    // The channel of a message or a draft, which nobody else than the message decides. What only a mailbox has is an email.
    public static async Task<string> Channel(
        MessagesDbContext db,
        Guid? id,
        string missing,
        CancellationToken ct
    ) =>
        id == null
            ? MessageChannels.Email
            : await db.Messages.Where(row => row.Id == id).Select(row => row.Channel).SingleOrDefaultAsync(ct)
                ?? throw new ApiErrorException(missing, 404);

    // Nothing of a message is ever kept without the key of its user.
    public async Task<UserKey> Key(CancellationToken ct) =>
        await keys.Get(user.UserId, ct) ?? throw new ApiErrorException("messages_key_required", 409);

    // Null when the user has no key yet. Then no message of theirs exists.
    public Task<UserKey?> FindKey(CancellationToken ct) => keys.Get(user.UserId, ct);
}
