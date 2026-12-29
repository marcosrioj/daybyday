using System.Text.RegularExpressions;

namespace DayByDay.Sms.Business.Message.BusinessRules;

// Texts that bring a code, such as the one that signs somebody in. Whoever reads the code can use it, so only the user sees
// it, in DayByDay. OpenAI and the assistants never get such a text of another person.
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

    // Four to eight digits, also in two halves. Four digits that are a year are the date of something.
    [GeneratedRegex(
        @"(?<![0-9])(?:(?!(?:19|20)[0-9]{2}(?![0-9]))[0-9]{4,8}|[0-9]{3} [0-9]{3,4})(?![0-9])",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Digits();

    public static bool Has(string? text)
    {
        var words = ControlRules.Fold(text ?? "");
        return Word().IsMatch(words) && Digits().IsMatch(words);
    }

    public static string Hide(string text) => Has(text) ? Hidden : text;
}
