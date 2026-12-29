using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;

namespace DayByDay.Sms.Business.Message.BusinessRules;

// The name that starts every message to another person. It is always the first and last name of the user, who writes the
// message and answers for it. The product behind the service number is never named.
internal static class SenderRules
{
    // Empty while the user texts nobody.
    public static string Read(string? name)
    {
        var clean = SegmentRules.Clean(name);
        if (clean.Length > SmsLimits.MaxSender || clean.Contains('\n'))
        {
            throw Rejected($"Use one line of at most {SmsLimits.MaxSender} characters.");
        }
        return clean.Length == 0 || IsFull(clean)
            ? string.Join(' ', Words(clean))
            : throw Rejected("Write your first and last name.");
    }

    public static bool IsFull(string name) => Words(name).Count(word => word.Any(char.IsLetter)) > 1;

    private static string[] Words(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static ApiErrorException Rejected(string reason) =>
        ApiErrorException.Rejected("invalid_sms", "senderName", reason);
}
