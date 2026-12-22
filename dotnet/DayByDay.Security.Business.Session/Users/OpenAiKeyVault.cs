using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users;

// A member's OpenAI key and model choice, sealed by the same cipher and key file as their Google grant. The
// associated value is the user ID followed by a purpose label, so a payload copied to another user's row, or from
// the Google grants table into this one, does not open. The OpenAI feature calls it synchronously because its
// stores are synchronous, the same way the Gmail account checks read the Google grant.
public sealed class OpenAiKeyVault(
    Lazy<IDbContextFactory<SecurityDbContext>> database,
    TimeProvider clock,
    string? directory = null
) : IOpenAiKeyVault
{
    private static readonly byte[] Purpose = Encoding.ASCII.GetBytes("openai-key");

    private readonly GrantCipher cipher = GrantCipher.For(
        directory ?? Environment.GetEnvironmentVariable("DAY_GOOGLE_DIR")
    );

    public byte[]? Read(Guid userId) =>
        Guarded(() =>
        {
            using var db = database.Value.CreateDbContext();
            var payload = db
                .OpenAiKeys.AsNoTracking()
                .Where(row => row.UserId == userId)
                .Select(row => row.Payload)
                .SingleOrDefault();
            if (payload == null)
            {
                return null;
            }
            try
            {
                return cipher.Open(payload, Associated(userId));
            }
            catch (CryptographicException)
            {
                // A restored dump without the key, or a row moved to another user, is the same as no key.
                return null;
            }
        });

    public void Write(Guid userId, byte[] document) =>
        Guarded<object?>(() =>
        {
            var payload = cipher.Seal(document, Associated(userId));
            using var db = database.Value.CreateDbContext();
            var now = clock.GetUtcNow();
            if (!Replace(db, userId, payload, now))
            {
                db.OpenAiKeys.Add(
                    new OpenAiKeyEntry
                    {
                        UserId = userId,
                        Payload = payload,
                        CreatedUtc = now,
                        UpdatedUtc = now,
                    }
                );
                try
                {
                    db.SaveChanges();
                }
                catch (DbUpdateException)
                {
                    // Another request stored the first document between the update and the insert.
                    db.ChangeTracker.Clear();
                    Replace(db, userId, payload, now);
                }
            }
            return null;
        });

    public bool Remove(Guid userId) =>
        Guarded(() =>
        {
            using var db = database.Value.CreateDbContext();
            return db.OpenAiKeys.Where(row => row.UserId == userId).ExecuteDelete() > 0;
        });

    private static bool Replace(SecurityDbContext db, Guid userId, byte[] payload, DateTimeOffset now) =>
        db.OpenAiKeys.Where(row => row.UserId == userId)
            .ExecuteUpdate(update =>
                update.SetProperty(row => row.Payload, payload).SetProperty(row => row.UpdatedUtc, now)
            ) > 0;

    private static byte[] Associated(Guid userId) => [.. userId.ToByteArray(), .. Purpose];

    // Anything that stops the database or the key file from being used reads as unavailable storage, the
    // same answer the OpenAI feature gave for an unusable private file.
    private static T Guarded<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception error)
            when (error is GrantKeyException or DbException or DbUpdateException or InvalidOperationException)
        {
            throw new ApiErrorException("openai_storage_unavailable", 503);
        }
    }
}
