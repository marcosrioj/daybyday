using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace DayByDay.Sms.Business.Message.BusinessRules;

// The form of a reply code: a letter and a digit, three times, such as T6Q4W8. Each place accepts either letters or digits,
// and the characters that are easy to confuse are left out, so no code spells a word.
internal static partial class CodeRules
{
    public const int Length = 6;

    // Stands for a code in a preview. It has the length of a real one and is not one, because 0 and 1 are never used.
    public const string Placeholder = "A0A0A0";

    private const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Digits = "23456789";

    public static string Create()
    {
        Span<char> code = stackalloc char[Length];
        for (var index = 0; index < Length; index++)
        {
            var set = index % 2 == 0 ? Letters : Digits;
            code[index] = set[RandomNumberGenerator.GetInt32(set.Length)];
        }
        return new string(code);
    }

    // The code in capitals, or null when the word is not one.
    public static string? Read(string? word)
    {
        var code = word?.ToUpperInvariant();
        if (code is not { Length: Length })
        {
            return null;
        }
        for (var index = 0; index < Length; index++)
        {
            if (!(index % 2 == 0 ? Letters : Digits).Contains(code[index]))
            {
                return null;
            }
        }
        return code;
    }

    // Every word of a text that has the form of a code, in capitals.
    public static IEnumerable<string> Find(string text) =>
        Form().Matches(text).Select(match => match.Value.ToUpperInvariant());

    // The text with another word in the place of each code. A postal code has the same form, so the caller says which ones
    // are codes.
    public static string Hide(string text, Func<string, bool> isCode, string instead) =>
        Form().Replace(text, match => isCode(match.Value.ToUpperInvariant()) ? instead : match.Value);

    [GeneratedRegex(
        "(?<![A-Za-z0-9])(?:[A-HJ-NP-Za-hj-np-z][2-9]){3}(?![A-Za-z0-9])",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Form();
}
