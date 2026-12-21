using System.Globalization;
using System.Text;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Text helpers shared by task and event searches.
internal static class PlanningText
{
    public const int MaxSearch = 100;
    public const int ExcerptLength = 200;

    // Lowercase text without combining marks, so "Reuniao" finds "Reunião" and the reverse.
    public static string Fold(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    public static bool Matches(string folded, params string?[] fields) =>
        fields.Any(field => Fold(field).Contains(folded, StringComparison.Ordinal));

    // Cut at a character boundary. A surrogate pair is never split.
    public static string Excerpt(string? value, int length = ExcerptLength)
    {
        var text = value?.Trim() ?? "";
        if (text.Length <= length)
        {
            return text;
        }
        var end = char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;
        return text[..end];
    }
}
