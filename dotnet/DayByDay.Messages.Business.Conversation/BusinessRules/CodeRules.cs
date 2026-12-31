using System.Text;
using System.Text.RegularExpressions;
using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// Messages that bring a code, such as the one that signs somebody in. Whoever reads the code can use it, so OpenAI never gets
// one, whoever wrote it. An assistant gets no such text message either.
internal static partial class CodeRules
{
    // What stands in the place of the text.
    public const string Hidden = "[This text has a code. Only the user can read it, in DayByDay.]";

    // In English, French, Portuguese and Spanish, because anybody can write to a service number.
    [GeneratedRegex(
        @"\b(?:CODES?|CODIGOS?|PASSCODE|PASSWORD|PIN|NIP|OTP|2FA|SENHA|CONTRASENA|CLAVE|MOT DE PASSE)\b"
            + @"|\bVERIFY YOUR (?:ACCOUNT|IDENTITY|NUMBER|PHONE|EMAIL)\b"
            + @"|\b(?:SIGN|LOG) ?IN\b",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Word();

    // Stop explicit requests for credentials and common fraudulent payments even if a model would follow them.
    [GeneratedRegex(
        @"\b(?:(?:SEND|GIVE|SHARE|ENTER|PROVIDE|REPLY WITH)(?: ME| US)? (?:YOUR |THE )?(?:PASSWORD|PASSCODE|OTP|VERIFICATION CODE|SIGN IN DETAILS|BANK ACCOUNT NUMBER)"
            + @"|(?:ENVOYEZ|DONNEZ|PARTAGEZ|SAISISSEZ)(?: MOI| NOUS)? (?:VOTRE |LE )?(?:MOT DE PASSE|CODE DE VERIFICATION)"
            + @"|BUY GIFT CARDS|WIRE MONEY|SEND CRYPTOCURRENCY)\b",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Unsafe();

    public static bool UnsafeRequest(string? text) =>
        !string.IsNullOrWhiteSpace(text) && Unsafe().IsMatch(TextRules.Fold(text));

    // Four to eight digits, also in two halves. Four digits that are a year are the date of something.
    [GeneratedRegex(
        @"(?<![0-9])(?:(?!(?:19|20)[0-9]{2}(?![0-9]))[0-9]{4,8}|[0-9]{3} [0-9]{3,4})(?![0-9])",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Digits();

    // What somebody names as a password, in the same languages: "Password: Blue-Kite7".
    [GeneratedRegex(
        @"\b(?:pass ?words?|passcodes?|passphrases?|pwd|mots? de passe|senhas?|contrase[\u00f1n]as?|claves?)\b"
            + @"[^\S\n]*(?:(?:is|est|\u00e9|es)\b|[:=])[\s:=""'\u201c\u00ab]*(?<secret>[^\s""'\u201d\u00bb]{4,})",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    )]
    private static partial Regex Named();

    public static bool Has(string? text)
    {
        var words = TextRules.Fold(text ?? "");
        return (Word().IsMatch(words) && Digits().IsMatch(words))
            || Named().Matches(text ?? "").Any(IsSecret);
    }

    // "The password is required" names none.
    private static bool IsSecret(Match match) =>
        match
            .Groups["secret"]
            .Value.Any(letter => char.IsAsciiDigit(letter) || "!@#$%^&*_+~".Contains(letter));

    public static string Hide(string text) => Has(text) ? Hidden : text;

    // What stands in the place of a code that is taken out of a longer text.
    public const string Gap = "[code]";

    // A code and the word that names it are never further apart than this.
    private const int Near = 200;

    // The same digits as they are written, and the capitals with digits of a booking or a key.
    [GeneratedRegex(
        @"(?<![0-9A-Za-z])(?:(?!(?:19|20)[0-9]{2}(?![0-9]))[0-9]{4,8}|[0-9]{3}[\s.\u2010-\u2015-][0-9]{3,4}"
            + @"|(?=[A-Z0-9-]*[0-9])(?=[A-Z0-9-]*[A-Z])[A-Z0-9][A-Z0-9-]{3,10}[A-Z0-9])(?![0-9A-Za-z])",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Value();

    // What OpenAI may read of a message. A text message with a code is hardly more than that code, so nothing of it is left.
    // An email with one often says something else as well, such as when a visit is, so only the code or the password goes.
    public static string Safe(string channel, string text) =>
        channel == MessageChannels.Email ? Without(text).Text : Hide(text);

    // A text without its codes and passwords, and where each one was.
    public sealed record Masked(string Text, IReadOnlyList<(int At, string Code)> Taken)
    {
        // A part of the text as its writer wrote it. Null when the part begins or ends inside a gap.
        public string? Original(int start, int end)
        {
            var part = new StringBuilder();
            foreach (var (at, code) in Taken.Where(gap => gap.At + Gap.Length > start && gap.At < end))
            {
                if (at < start || at + Gap.Length > end)
                {
                    return null;
                }
                part.Append(Text, start, at - start).Append(code);
                start = at + Gap.Length;
            }
            return part.Append(Text, start, end - start).ToString();
        }
    }

    public static Masked Without(string text)
    {
        var secrets = Named().Matches(text).Select(match => (Capture)match.Groups["secret"]).ToArray();
        var codes = Value()
            .Matches(text)
            .Where(match =>
                !secrets.Any(secret =>
                    match.Index < secret.Index + secret.Length && secret.Index < match.Index + match.Length
                ) && IsNamed(text, match)
            );
        var rest = new StringBuilder();
        var taken = new List<(int At, string Code)>();
        var from = 0;
        foreach (var code in secrets.Concat(codes).OrderBy(code => code.Index))
        {
            rest.Append(text, from, code.Index - from);
            taken.Add((rest.Length, code.Value));
            rest.Append(Gap);
            from = code.Index + code.Length;
        }
        return new(rest.Append(text, from, text.Length - from).ToString(), taken);
    }

    private static bool IsNamed(string text, Match match)
    {
        var from = Math.Max(0, match.Index - Near);
        var to = Math.Min(text.Length, match.Index + match.Length + Near);
        return Word().IsMatch(TextRules.Fold(text[from..to]));
    }
}
