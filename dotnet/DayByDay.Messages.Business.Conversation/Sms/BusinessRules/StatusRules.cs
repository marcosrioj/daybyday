using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

// The statuses of a provider in one order. Reports arrive late, twice and out of order, so a status never goes back.
internal static class StatusRules
{
    public const string Accepted = "accepted";
    public const string Queued = "queued";
    public const string Sending = "sending";
    public const string Sent = "sent";
    public const string Delivered = "delivered";
    public const string Undelivered = "undelivered";
    public const string Failed = "failed";
    public const string Canceled = "canceled";

    private const int Final = 50;

    // Created and unknown come before every report, because each report proves that the provider has the message.
    private static int Rank(string status) =>
        status switch
        {
            AttemptEntry.Created or AttemptEntry.Unknown => 0,
            Accepted => 10,
            Queued => 20,
            Sending => 30,
            Sent => 40,
            Delivered or Undelivered or Failed or Canceled or AttemptEntry.Rejected => Final,
            _ => -1,
        };

    public static bool IsKnown(string status) => Rank(status) >= 0;

    public static bool IsFinal(string status) => Rank(status) == Final;

    // Next is the status to keep. Conflict says that the provider reported another end than before. A check asks the
    // provider for the present state, so its answer wins over an earlier report.
    public static (string Next, bool Conflict) Merge(string current, string reported, bool check)
    {
        if (current == reported || !IsKnown(reported))
        {
            return (current, false);
        }
        if (IsFinal(current) && IsFinal(reported))
        {
            return check ? (reported, false) : (current, true);
        }
        return Rank(reported) > Rank(current) ? (reported, false) : (current, false);
    }

    // What the owner sees. Accepted by the provider is not sent, and sent is not delivered.
    public static string Message(string status) =>
        status switch
        {
            Accepted or Queued or Sending => MessageStates.Accepted,
            Sent => MessageStates.Sent,
            Delivered => MessageStates.Delivered,
            Undelivered or Failed or AttemptEntry.Rejected => MessageStates.Failed,
            Canceled => MessageStates.Cancelled,
            _ => MessageStates.Unknown,
        };

    // A short reason for the provider's error codes that a person can act on.
    public static string? Reason(int? code) =>
        code switch
        {
            null or 0 => null,
            21211 or 21217 => "invalid_number",
            21408 => "country_blocked",
            21610 => "opted_out",
            21614 or 30006 => "not_a_mobile",
            30003 or 30005 => "unreachable",
            21606 or 21659 or 21660 or 21712 => "sender_invalid",
            30004 => "blocked",
            30007 => "filtered",
            30032 or 30034 or 30035 => "unregistered",
            20003 => "credentials",
            _ => "provider_error",
        };
}
