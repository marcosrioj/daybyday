using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

internal static class ParticipantRules
{
    // Empty when the user gave none, because a number is enough to text somebody.
    public static string Name(string? name)
    {
        var clean = TextRules.Clean(name);
        return clean.Length > MessageLimits.MaxName || clean.Contains('\n')
            ? throw ApiErrorException.Rejected(
                "invalid_message",
                "name",
                $"Use one line of at most {MessageLimits.MaxName} characters."
            )
            : clean;
    }

    public static string Language(string? language) =>
        language is WordingRules.English or WordingRules.French
            ? language
            : throw ApiErrorException.Rejected("invalid_message", "language", "Use en or fr.");

    // What stands for a person: the name, or the address of somebody without one.
    public static string Label(string channel, string name, string address, bool whole) =>
        name.Length > 0 ? name : Address(channel, address, whole);

    // A phone shows its last digits only, unless the user themselves needs the whole number. An email address says what a
    // user has to compare, so it stays as it is.
    public static string Address(string channel, string address, bool whole) =>
        channel != MessageChannels.Sms ? address
        : whole ? PhoneRules.Show(address)
        : PhoneRules.Mask(address);
}
