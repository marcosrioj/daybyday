using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Security.Business.Session.Encryption.Commands.ChangeEncryptionKey;

// Everything the user keeps is opened with the key they have, or taken as plain text when they have none, and encrypted
// with a new random one. The rows and the key change in one transaction, so a failure at any point leaves the earlier key
// and every row as they were, and a row never waits between two keys.
internal sealed class ChangeEncryptionKeyCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    UserKeys keys,
    IEnumerable<IUserDataSealer> sealers,
    ICurrentUser user,
    IChangeLog log,
    TimeProvider clock,
    IUserWork? work = null
) : IRequestHandler<ChangeEncryptionKeyCommand, bool>
{
    private const long Lock = 7443006;

    // A user at every limit is done in far less. A stuck one gives up and keeps the earlier key.
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);

    public async Task<bool> Handle(ChangeEncryptionKeyCommand command, CancellationToken ct)
    {
        var owner = user.UserId;
        // Nothing of this user may read or write between the two keys: requests, assistants, sync and mail wait, as for a
        // restore. Without a gate (a test host) there is nothing to pause.
        using var paused = work == null ? null : await work.Pause(owner, ct);
        // From here a browser that goes away does not stop it. The page asks for the state when it comes back.
        using var deadline = new CancellationTokenSource(Longest);
        var created = await Change(owner, deadline.Token);
        await log.Record(
            "encryption_key_change",
            "encryption",
            new FieldChange("Encryption key", null, created ? "Created" : "Changed")
        );
        return true;
    }

    // Answers whether this was the first key of the user.
    private async Task<bool> Change(Guid owner, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.AcquireLock(Lock, owner, ct);
        var row = await db.Users.SingleOrDefaultAsync(item => item.Id == owner, ct)
            ?? throw ApiErrorException.Denied;
        var now = clock.GetUtcNow();
        EncryptionRules.CheckInterval(row.KeyChangedUtc, now);
        var current = keys.Open(owner, row.EncryptionKey);
        var (next, stored) = await keys.Create(db, owner, ct);
        foreach (var sealer in sealers)
        {
            await sealer.Seal(owner, current, next, transaction.GetDbTransaction(), ct);
        }
        row.EncryptionKey = stored;
        row.KeyChangedUtc = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return current == null;
    }
}
