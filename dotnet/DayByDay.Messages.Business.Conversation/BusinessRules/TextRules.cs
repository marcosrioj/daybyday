using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

internal static class TextRules
{
    // Characters that word processors and phones put in, with the plain ones that say the same.
    private static readonly FrozenDictionary<char, string> Plain = new Dictionary<char, string>
    {
        ['\u2018'] = "'",
        ['\u2019'] = "'",
        ['\u201a'] = "'",
        ['\u201c'] = "\"",
        ['\u201d'] = "\"",
        ['\u201e'] = "\"",
        ['\u00ab'] = "\"",
        ['\u00bb'] = "\"",
        ['\u2010'] = "-",
        ['\u2011'] = "-",
        ['\u2012'] = "-",
        ['\u2013'] = "-",
        ['\u2014'] = "-",
        ['\u2026'] = "...",
        ['\u00a0'] = " ",
        ['\u2009'] = " ",
        ['\u202f'] = " ",
        ['\t'] = " ",
    }.ToFrozenDictionary();

    // At most this many characters, and never half of a pair.
    public static string Cut(string text, int most) =>
        text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)];

    // The same with dots for what is left out, on one line, for a list.
    public static string Short(string text, int most)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= most ? line : Cut(line, most - 3) + "...";
    }

    // The text with plain punctuation, one line ending and no control character. What the person sees in the preview is
    // what is sent.
    public static string Clean(string? text)
    {
        var result = new StringBuilder(text?.Length ?? 0);
        foreach (var c in (text ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'))
        {
            if (Plain.TryGetValue(c, out var plain))
            {
                result.Append(plain);
            }
            else if (c == '\n' || !char.IsControl(c))
            {
                result.Append(c);
            }
        }
        return result.ToString().Trim();
    }

    // Capitals without accents or punctuation, with one space between words.
    public static string Fold(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
            {
                result.Append(char.ToUpperInvariant(c));
            }
            else if (
                CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark
                && result.Length > 0
                && result[^1] != ' '
            )
            {
                result.Append(' ');
            }
        }
        return result.ToString().TrimEnd();
    }
}
