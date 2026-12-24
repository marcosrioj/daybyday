using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Security.Business.Session.Encryption;

// A user creates or changes their key at most once a month, because each time everything they keep is written again. The
// key that came with the account does not count.
internal static class EncryptionRules
{
    // When the user may change the key again, or null when they may do it now.
    public static DateTimeOffset? NextChange(DateTimeOffset? changed, DateTimeOffset now) =>
        changed?.AddMonths(1) is { } next && next > now ? next : null;

    public static void CheckInterval(DateTimeOffset? changed, DateTimeOffset now)
    {
        if (NextChange(changed, now) != null)
        {
            throw new ApiErrorException("key_change_too_soon", 409);
        }
    }
}
