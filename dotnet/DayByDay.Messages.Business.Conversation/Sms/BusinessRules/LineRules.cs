using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

// What an admin enters about a service number.
internal static partial class LineRules
{
    // The messaging service of simulated numbers. They share one, as the numbers of one sender do.
    public const string SimulatedService = "MG00000000000000000000000000000000";

    public static string Label(string? label)
    {
        var clean = TextRules.Clean(label);
        return clean.Length is 0 or > SmsLimits.MaxLabel || clean.Contains('\n')
            ? throw Rejected("label", $"Use 1 to {SmsLimits.MaxLabel} characters.")
            : clean;
    }

    public static string Reference(string? reference)
    {
        var clean = TextRules.Clean(reference);
        return clean.Length > SmsLimits.MaxReference || clean.Contains('\n')
            ? throw Rejected("registrationReference", $"Use at most {SmsLimits.MaxReference} characters.")
            : clean;
    }

    public static string PhoneSid(string? sid) =>
        sid != null && Phone().IsMatch(sid)
            ? sid
            : throw Rejected("phoneSid", "Use the ID of the number: PN and 32 characters.");

    public static string ServiceSid(string? sid) =>
        sid != null && Service().IsMatch(sid)
            ? sid
            : throw Rejected("serviceSid", "Use the ID of the messaging service: MG and 32 characters.");

    public static string Status(string? status) =>
        status is LineEntry.Active or LineEntry.Suspended or LineEntry.Retired
            ? status
            : throw Rejected("status", "Use active, suspended or retired.");

    public static string Registration(string? registration) =>
        registration
            is LineEntry.Unverified
                or LineEntry.PendingRegistration
                or LineEntry.Approved
                or LineEntry.NotRequired
                or LineEntry.Rejected
            ? registration
            : throw Rejected("registration", "Use unverified, pending, approved, not_required or rejected.");

    // An approval counts only with a note that says where its evidence is.
    public static bool Settled(string registration) =>
        registration is LineEntry.Approved or LineEntry.NotRequired;

    public static ApiErrorException Rejected(string field, string reason) =>
        ApiErrorException.Rejected("invalid_message", field, reason);

    [GeneratedRegex(@"\APN[0-9a-f]{32}\z")]
    private static partial Regex Phone();

    [GeneratedRegex(@"\AMG[0-9a-f]{32}\z")]
    private static partial Regex Service();
}
