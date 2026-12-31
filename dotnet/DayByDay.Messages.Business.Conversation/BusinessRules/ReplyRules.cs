using System.Globalization;
using System.Text.RegularExpressions;
using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// The few texts that mean one thing by themselves: DONE, SNOOZE 30 and CONFIRM, and in French FAIT, RAPPEL 30 and CONFIRMER.
// Capitals, accents and punctuation make no difference. Any other text is somebody's own words.
internal static partial class ReplyRules
{
    public const string Done = "DONE";
    public const string Snooze = "SNOOZE";
    public const string Confirm = "CONFIRM";

    // Minutes is set for SNOOZE only. It is 0 when something else stands behind the word, or a number outside the limits. Such
    // a text is still for DayByDay and for no person.
    public sealed record Command(string Word, int Minutes = 0);

    [GeneratedRegex(
        @"\A(?:SNOOZE|RAPPEL)(?: ([0-9]{1,4})(?: MIN| MINUTES?)?)?\z",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Later();

    // Null when the message is not exactly one of them.
    public static Command? Read(string? text)
    {
        var words = TextRules.Fold(text ?? "");
        if (words is "DONE" or "FAIT")
        {
            return new(Done);
        }
        if (words is "CONFIRM" or "CONFIRMER")
        {
            return new(Confirm);
        }
        if (words.Split(' ')[0] is not ("SNOOZE" or "RAPPEL"))
        {
            return null;
        }
        var later = Later().Match(words);
        var minutes =
            !later.Success ? 0
            : later.Groups[1] is { Success: true } number
                ? int.Parse(number.ValueSpan, CultureInfo.InvariantCulture)
            : MessageLimits.UsualSnooze;
        return new(Snooze, IsSnooze(minutes) ? minutes : 0);
    }

    // Even an affirmative model answer cannot turn a question or an explicit condition into a commitment.
    [GeneratedRegex(
        @"\b(?:IF|UNLESS|PROVIDED THAT|AS LONG AS|MAYBE|SI|SAUF SI|A CONDITION|PEUT ETRE|DESDE QUE|SO SE|TALVEZ|A MENOS QUE)\b",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Conditional();

    public static bool Unconditional(string text) =>
        !string.IsNullOrWhiteSpace(text)
        && !text.Contains('?')
        && !Conditional().IsMatch(TextRules.Fold(text));

    public static bool IsSnooze(int? minutes) =>
        minutes is >= MessageLimits.MinSnooze and <= MessageLimits.MaxSnooze;
}
