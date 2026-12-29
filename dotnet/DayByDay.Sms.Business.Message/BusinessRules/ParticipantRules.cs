using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;

namespace DayByDay.Sms.Business.Message.BusinessRules;

internal static class ParticipantRules
{
    public static string Name(string? name)
    {
        var clean = SegmentRules.Clean(name);
        return clean.Length is 0 or > SmsLimits.MaxName || clean.Contains('\n')
            ? throw ApiErrorException.Rejected(
                "invalid_sms",
                "name",
                $"Use 1 to {SmsLimits.MaxName} characters."
            )
            : clean;
    }

    public static string Language(string? language) =>
        language is WordingRules.English or WordingRules.French
            ? language
            : throw ApiErrorException.Rejected("invalid_sms", "language", "Use en or fr.");
}
