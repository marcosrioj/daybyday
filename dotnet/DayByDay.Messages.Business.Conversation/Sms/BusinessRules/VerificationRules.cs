using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

// Limits on one-time codes, so that nobody uses DayByDay to flood a phone or to guess a code.
internal static class VerificationRules
{
    // The provider forgets a code after ten minutes.
    public static readonly TimeSpan Life = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendAfter = TimeSpan.FromMinutes(1);

    // How recently a person must have signed in to replace the phone they connected before.
    public static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

    public const int MaxChecks = 5;
    public const int MaxSends = 3;

    public const int UserPerDay = 5;
    public const int PhonePerDay = 5;
    public const int AddressPerHour = 10;
    public const int ChecksPerHour = 15;

    public static ApiErrorException TooMany(DateTimeOffset now, TimeSpan window) =>
        new("sms_limit", 429)
        {
            Details = new Dictionary<string, object?>
            {
                ["retryAfterSeconds"] = (int)
                    (window - TimeSpan.FromTicks(now.UtcTicks % window.Ticks)).TotalSeconds,
            },
        };

    // Four to ten digits, without the spaces a person may type.
    public static string? ReadCode(string? code)
    {
        var digits = code?.Replace(" ", "", StringComparison.Ordinal);
        return digits is { Length: >= 4 and <= 10 } && digits.All(char.IsAsciiDigit) ? digits : null;
    }
}
