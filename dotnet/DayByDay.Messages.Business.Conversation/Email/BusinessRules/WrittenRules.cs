using System.Text.RegularExpressions;
using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.Email.BusinessRules;

// Tells what somebody wrote in an email from what their mail program put around it: the message they answer or pass on, and
// their signature. Only the first part can mean something new. A DONE that is quoted is not said again.
internal static partial class WrittenRules
{
    // Each one is a line that starts a part that somebody wrote earlier, in the languages of common mail programs.
    [GeneratedRegex(
        @"\A(?:-{2,}|_{2,}|\*{2,})?\s*(?:Original Message|Original Appointment|Message d'origine|Message original|Mensagem original|Mensaje original|Ursprüngliche Nachricht|Messaggio originale|(?<forward>Forwarded message|Message transféré|Mensagem encaminhada|Mensaje reenviado|Weitergeleitete Nachricht|Messaggio inoltrato))\s*:?\s*(?:-{2,}|_{2,}|\*{2,})?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Separator();

    [GeneratedRegex(
        @"\A(?:Begin forwarded message|Début du message (?:transféré|réexpédié)|Início da mensagem (?:encaminhada|reencaminhada)|Inicio del mensaje reenviado|Anfang der weitergeleiteten Nachricht|Inizio messaggio inoltrato)\s*:\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Begins();

    // "On Fri, Jan 8, 2027 at 9:12 AM Sam <sam@example.com> wrote:", which programs also break over several lines.
    [GeneratedRegex(
        @"\A(?:On|Le|Em|El|Am|Il|Op|Den|W dniu|Dnia)\s.{6,300}(?:wrote|writes|a écrit|escreveu|escribió|schrieb.{0,120}|ha scritto|schreef.{0,120}|skrev.{0,120}|napisał(?:\(a\))?)\s*:\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Attribution();

    [GeneratedRegex(
        @"\A\*?(?:From|De|Von|Da|Van)\s?:\*?\s+\S",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex From();

    [GeneratedRegex(
        @"\A\*?(?:Sent|Date|To|Subject|Cc|Envoyé|À|Objet|Enviad[oa](?: em| el)?|Para|Assunto|Asunto|Fecha|Data|Gesendet|Datum|An|Betreff|Inviato|A|Oggetto|Aan|Onderwerp)\s?:\*?\s+\S",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Header();

    // What a phone adds below a message by itself.
    [GeneratedRegex(
        @"\A(?:Sent from (?:my|Mail|Outlook|Yahoo)\b.*|Get Outlook for .*|Envoyé (?:de|depuis|à partir de)(?: mon| Outlook)?\b.*|Obtenir Outlook pour .*|Enviado (?:do|de|desde)(?: meu| mi| Outlook)?\b.*|Von mein\w* .* gesendet|Inviato da .*)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Device();

    // New is what the writer said now. Earlier is what somebody said before, with everything below it.
    public sealed record Parts(string New, string Earlier)
    {
        // A forwarded request can stand alone. A quoted answer or a signature cannot.
        public bool CanSort
        {
            get
            {
                var first = Earlier.Split('\n', 2)[0].Trim();
                return New.Length > 0
                    || Begins().IsMatch(first)
                    || Separator().Match(first).Groups["forward"].Success;
            }
        }
    }

    // What a message says by itself. A text message quotes nothing.
    public static string Words(string channel, string text) =>
        channel == MessageChannels.Email ? Split(text).New : text;

    public static Parts Split(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var cut = Cut(lines);
        static bool Signature(string line) => line.TrimEnd() is "--" or "—";
        var signature = Array.FindIndex(lines, 0, cut, Signature);
        var own = lines[..(signature >= 0 ? signature : cut)].Reverse().SkipWhile(IsTail).Reverse().ToArray();
        if (signature < 0 && own.All(string.IsNullOrWhiteSpace) && cut < lines.Length)
        {
            // Some people write their answers between or below the quoted lines.
            own =
            [
                .. lines[cut..]
                    .TakeWhile(line => !Signature(line))
                    .Where(line => !IsQuoted(line) && !Attribution().IsMatch(line.Trim())),
            ];
            own = Cut(own) is var next && next < own.Length ? own[..next] : own;
        }
        return new(string.Join('\n', own).Trim(), string.Join('\n', lines[cut..]).Trim());
    }

    // The first line that is not the writer's own.
    private static int Cut(string[] lines)
    {
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].Trim();
            if (
                IsQuoted(line)
                || Separator().IsMatch(line)
                || Begins().IsMatch(line)
                || IsAttribution(lines, index)
                || IsHeader(lines, index)
            )
            {
                return index;
            }
        }
        return lines.Length;
    }

    private static bool IsQuoted(string line) => line.TrimStart().StartsWith('>');

    // On one line or broken over up to three. Any other line that ends with a colon right above quoted lines counts too, for
    // the languages that are not named above.
    private static bool IsAttribution(string[] lines, int index)
    {
        var joined = "";
        for (var next = index; next < Math.Min(lines.Length, index + 3); next++)
        {
            if (string.IsNullOrWhiteSpace(lines[next]))
            {
                break;
            }
            joined = $"{joined} {lines[next].Trim()}".Trim();
            if (Attribution().IsMatch(joined))
            {
                return true;
            }
        }
        var below = lines.Skip(index + 1).FirstOrDefault(line => !string.IsNullOrWhiteSpace(line));
        return lines[index].TrimEnd().EndsWith(':')
            && lines[index].Contains('@')
            && below != null
            && IsQuoted(below);
    }

    // The block of headers that Outlook and others put above the earlier message.
    private static bool IsHeader(string[] lines, int index) =>
        From().IsMatch(lines[index].Trim())
        && lines.Skip(index + 1).Take(5).Count(line => Header().IsMatch(line.Trim())) >= 2;

    private static bool IsTail(string line) =>
        string.IsNullOrWhiteSpace(line) || Device().IsMatch(line.Trim());
}
