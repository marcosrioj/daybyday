using System.Globalization;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// How other people's words and the times stand in a request to OpenAI.
internal static class PromptText
{
    // Enough of an earlier message to know what it was about.
    private const int MaxLine = 300;

    // The quotes that enclose untrusted text never stand inside it.
    public static string Plain(string text) =>
        text.ReplaceLineEndings("\n").Replace("\"\"\"", "\" \" \"", StringComparison.Ordinal);

    public static string Line(string text)
    {
        var line = Plain(text).ReplaceLineEndings(" ");
        return line.Length <= MaxLine
            ? line
            : line[..(char.IsHighSurrogate(line[MaxLine - 1]) ? MaxLine - 1 : MaxLine)] + "...";
    }

    public static string Quoted(string text) => $"\"{Line(text)}\"";

    public static string Local(DateTimeOffset time, TimeZoneInfo zone) =>
        TimeZoneInfo
            .ConvertTime(time, zone)
            .ToString("yyyy-MM-dd HH:mm (dddd)", CultureInfo.InvariantCulture);
}
