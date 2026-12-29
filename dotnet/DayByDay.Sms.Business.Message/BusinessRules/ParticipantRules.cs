using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;

namespace DayByDay.Sms.Business.Message.BusinessRules;

internal static class ParticipantRules
{
    // Empty when the user gave none, because a number is enough to text somebody.
    public static string Name(string? name)
    {
        var clean = SegmentRules.Clean(name);
        return clean.Length > SmsLimits.MaxName || clean.Contains('\n')
            ? throw ApiErrorException.Rejected(
                "invalid_sms",
                "name",
                $"Use one line of at most {SmsLimits.MaxName} characters."
            )
            : clean;
    }

    public static string Language(string? language) =>
        language is WordingRules.English or WordingRules.French
            ? language
            : throw ApiErrorException.Rejected("invalid_sms", "language", "Use en or fr.");

    // What stands for a person: the name, or the number of somebody without one. Only the user sees the whole number.
    public static string Label(string name, string number, bool whole) =>
        name.Length > 0 ? name
        : whole ? PhoneRules.Show(number)
        : PhoneRules.Mask(number);
}
