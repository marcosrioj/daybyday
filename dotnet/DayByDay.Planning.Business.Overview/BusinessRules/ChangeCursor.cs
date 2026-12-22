using System.Buffers.Text;
using System.Globalization;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Planning.Business.Overview.BusinessRules;

// An opaque position in time. Callers store it and send it back. It carries no data.
internal static class ChangeCursor
{
    // A position older than a week is refused, so a caller that was away for long reads everything again.
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);
    private const string Prefix = "c1.";

    public static string Issue(DateTimeOffset at) =>
        Prefix
        + Base64Url.EncodeToString(
            Encoding.ASCII.GetBytes(
                at.UtcDateTime.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)
            )
        );

    public static DateTimeOffset Read(string cursor, DateTimeOffset now)
    {
        DateTimeOffset at;
        try
        {
            if (
                !cursor.StartsWith(Prefix, StringComparison.Ordinal)
                || cursor.Length > 64
                || !DateTimeOffset.TryParseExact(
                    Encoding.ASCII.GetString(Base64Url.DecodeFromChars(cursor.AsSpan(Prefix.Length))),
                    "yyyyMMddHHmmssfff",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out at
                )
            )
            {
                throw new ApiErrorException("invalid_cursor");
            }
        }
        catch (FormatException)
        {
            throw new ApiErrorException("invalid_cursor");
        }
        if (at > now.AddMinutes(5))
        {
            throw new ApiErrorException("invalid_cursor");
        }
        if (now - at > Lifetime)
        {
            throw new ApiErrorException("cursor_expired");
        }
        return at;
    }
}
