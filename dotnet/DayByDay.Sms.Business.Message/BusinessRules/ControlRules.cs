using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DayByDay.Sms.Business.Message.BusinessRules;

// Words that decide whether a person wants messages at all. They come before every command, in English and in French.
internal static partial class ControlRules
{
    public const string Stop = "stop";
    public const string Start = "start";
    public const string Help = "help";

    // The provider reacts to these by itself and confirms them, so DayByDay does not write a second time.
    private static readonly HashSet<string> ProviderWords = new(StringComparer.Ordinal)
    {
        "STOP",
        "STOPALL",
        "UNSUBSCRIBE",
        "CANCEL",
        "END",
        "QUIT",
        "REVOKE",
        "OPTOUT",
        "START",
        "UNSTOP",
        "HELP",
        "INFO",
    };

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "STOP",
        "STOPALL",
        "STOP ALL",
        "UNSUBSCRIBE",
        "CANCEL",
        "END",
        "QUIT",
        "REVOKE",
        "OPTOUT",
        "OPT OUT",
        "ARRET",
        "ARRETER",
        "ARRETEZ",
        "DESABONNER",
        "DESABONNEMENT",
        "DESINSCRIRE",
        "DESINSCRIPTION",
        "ANNULER",
        "FIN",
    };

    private static readonly HashSet<string> StartWords = new(StringComparer.Ordinal)
    {
        "START",
        "UNSTOP",
        "COMMENCER",
        "REPRENDRE",
        "REABONNER",
    };

    private static readonly HashSet<string> HelpWords = new(StringComparer.Ordinal)
    {
        "HELP",
        "INFO",
        "AIDE",
    };

    // A request in other words that leaves no doubt. When in doubt the person keeps their choice and the owner reads it.
    [GeneratedRegex(
        @"\b(?:STOP|QUIT|CEASE) (?:TEXTING|MESSAGING|SENDING|CONTACTING)\b"
            + @"|\b(?:DO NOT|DONT|DON T|NEVER) (?:TEXT|MESSAGE|CONTACT|SMS) (?:ME|US|THIS NUMBER)\b"
            + @"|\b(?:REMOVE|TAKE) (?:ME|MY NUMBER|THIS NUMBER) (?:OFF|FROM)\b"
            + @"|\bNO MORE (?:TEXTS|MESSAGES|SMS)\b"
            + @"|\bUNSUBSCRIBE ME\b|\bOPT ME OUT\b"
            + @"|\bNE M (?:ENVOYEZ|ENVOIE|ECRIVEZ|ECRIS|TEXTEZ|TEXTE|CONTACTEZ) PLUS\b"
            + @"|\b(?:ARRETEZ|ARRETE|CESSEZ) DE (?:M|ME)\b"
            + @"|\APLUS DE (?:TEXTOS|MESSAGES|SMS)\b"
            + @"|\b(?:RETIREZ|DESABONNEZ|DESINSCRIVEZ) MOI\b",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Withdrawal();

    // What a message asks for, or null. Clear says that it was asked in other words than one of the known ones.
    public static (string? Control, bool Clear) Read(string? text)
    {
        var words = Fold(text ?? "");
        return StopWords.Contains(words) ? (Stop, false)
            : StartWords.Contains(words) ? (Start, false)
            : HelpWords.Contains(words) ? (Help, false)
            : Withdrawal().IsMatch(words) ? (Stop, true)
            : (null, false);
    }

    // Whether the provider answers this message itself, also when it does not say so.
    public static bool AnsweredByProvider(string? text) => ProviderWords.Contains(Fold(text ?? ""));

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
