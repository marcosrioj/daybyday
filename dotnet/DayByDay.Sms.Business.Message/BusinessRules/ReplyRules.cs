using System.Globalization;
using DayByDay.Models.Sms.Constants;

namespace DayByDay.Sms.Business.Message.BusinessRules;

// Reads one text message as at most one command. The word comes first, the code second and nothing else is a command. What
// follows ASK or REPLY is text for a person: it is never read again, not even when it looks like a command.
internal static class ReplyRules
{
    public const string Done = "DONE";
    public const string Snooze = "SNOOZE";
    public const string Confirm = "CONFIRM";
    public const string Ask = "ASK";
    public const string Reply = "REPLY";

    // The French words mean the same as the English ones.
    private static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        [Done] = Done,
        ["FAIT"] = Done,
        [Snooze] = Snooze,
        ["RAPPEL"] = Snooze,
        [Confirm] = Confirm,
        ["CONFIRMER"] = Confirm,
        [Ask] = Ask,
        ["QUESTION"] = Ask,
        [Reply] = Reply,
        ["REPONDRE"] = Reply,
    };

    // Text is what follows the code, and Minutes is set for SNOOZE only.
    public sealed record Command(string Word, string Code, string Text, int Minutes);

    // Null when the message is not exactly one command.
    public static Command? Read(string? text)
    {
        var rest = (text ?? "").Trim();
        if (Next(ref rest) is not { } first || !Words.TryGetValue(ControlRules.Fold(first), out var word))
        {
            return null;
        }
        if (Next(ref rest) is not { } second || CodeRules.Read(second) is not { } code)
        {
            return null;
        }
        switch (word)
        {
            case Ask or Reply:
                return rest.Length is > 0 and <= SmsLimits.MaxText ? new(word, code, rest, 0) : null;
            case Snooze:
                return
                    int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
                    && minutes is >= SmsLimits.MinSnooze and <= SmsLimits.MaxSnooze
                    ? new(word, code, "", minutes)
                    : null;
            default:
                return rest.Length == 0 ? new(word, code, "", 0) : null;
        }
    }

    // Takes the first word off the text.
    private static string? Next(ref string text)
    {
        if (text.Length == 0)
        {
            return null;
        }
        var end = text.AsSpan().IndexOfAny(" \n\t");
        var word = end < 0 ? text : text[..end];
        text = end < 0 ? "" : text[end..].TrimStart();
        return word;
    }
}
