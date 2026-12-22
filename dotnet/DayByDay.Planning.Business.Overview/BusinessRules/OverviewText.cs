using System.Globalization;
using System.Text;

namespace DayByDay.Planning.Business.Overview.BusinessRules;

internal static class OverviewText
{
    public const int MaxQuery = 100;
    private const int Before = 60;
    private const int After = 100;

    // Lowercase text without combining marks, so "reuniao" finds "Reunião" and the reverse.
    public static string Fold(string value)
    {
        var folded = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                folded.Append(char.ToLowerInvariant(c));
            }
        }
        return folded.ToString().Normalize(NormalizationForm.FormC);
    }

    public static string Clip(string? value, int length)
    {
        var text = Collapse(value);
        if (text.Length <= length)
        {
            return text;
        }
        var end = char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;
        return text[..end] + "…";
    }

    // The text around the first match, or the start of the text when only another field matched.
    public static string Snippet(string? text, string term)
    {
        var collapsed = Collapse(text);
        if (collapsed.Length == 0)
        {
            return "";
        }
        // Fold one character at a time and remember where each folded character came from.
        var folded = new StringBuilder();
        var origin = new List<int>();
        for (var i = 0; i < collapsed.Length; i++)
        {
            foreach (var c in Fold(collapsed[i].ToString()))
            {
                folded.Append(c);
                origin.Add(i);
            }
        }
        var at = folded.ToString().IndexOf(Fold(term), StringComparison.Ordinal);
        if (at < 0)
        {
            return Clip(collapsed, Before + After);
        }
        var start = Math.Max(0, origin[at] - Before);
        var end = Math.Min(
            collapsed.Length,
            origin[Math.Min(at + Fold(term).Length, origin.Count) - 1] + 1 + After
        );
        if (start > 0 && char.IsLowSurrogate(collapsed[start]))
        {
            start--;
        }
        if (end < collapsed.Length && char.IsHighSurrogate(collapsed[end - 1]))
        {
            end--;
        }
        return (start > 0 ? "…" : "") + collapsed[start..end] + (end < collapsed.Length ? "…" : "");
    }

    // A mailbox search reads these as operators. Letters and digits are what a plain search needs.
    public static string MailQuery(string term) =>
        string.Join(
            ' ',
            term.Split(
                    [' ', '\t', '\r', '\n', ':', '"', '(', ')', '{', '}', '-', '\\'],
                    StringSplitOptions.RemoveEmptyEntries
                )
                .Where(word =>
                    !word.Equals("OR", StringComparison.Ordinal)
                    && !word.Equals("AND", StringComparison.Ordinal)
                )
        );

    private static string Collapse(string? value) =>
        string.Join(' ', (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
