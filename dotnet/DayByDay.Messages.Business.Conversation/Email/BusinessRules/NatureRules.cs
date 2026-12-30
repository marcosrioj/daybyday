using System.Text;
using System.Text.RegularExpressions;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Common.Persistence.Entities;

namespace DayByDay.Messages.Business.Conversation.Email.BusinessRules;

// Who or what wrote an email, as its headers say. Mail that a system sent by itself never reaches OpenAI. A calendar
// announces each new event by email, so an event made from such a message brought another announcement and another event.
internal static partial class NatureRules
{
    // No program nests the parts of a message deeper than this.
    private const int MaxDepth = 10;

    [GeneratedRegex(
        @"^Action:\s*(\w+)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant
    )]
    private static partial Regex Actions();

    // The addresses that Google Calendar documents for its notices. They write to mailboxes of every provider.
    private static readonly string[] Calendars =
    [
        "calendar-notification@google.com",
        "noreply-calendar-sync@google.com",
    ];

    // The names that mail servers use when they give a message back.
    private static readonly string[] Servers = ["mailer-daemon", "postmaster"];

    public static string Of(EmailPart? message)
    {
        var from = EmailMime.Address(EmailMime.Find(message, "From"));
        var automatic = Keyword(EmailMime.Find(message, "Auto-Submitted"));
        return IsReport(message) || Servers.Contains(from?.Split('@')[0]) ? EmailEntry.Bounce
            // A calendar may put the organizer in From and name itself in Sender.
            : Calendars.Contains(from)
            || Calendars.Contains(EmailMime.Address(EmailMime.Find(message, "Sender")))
                ? EmailEntry.Calendar
            : automatic == "auto-replied"
            || EmailMime.Find(message, "X-Autoreply") != null
            || EmailMime.Find(message, "X-Autorespond") != null
                ? EmailEntry.Away
            : EmailMime.Find(message, "List-Id") != null ? EmailEntry.List
            // Every keyword but "no" means that no person sent it.
            : automatic is not (null or "no") ? EmailEntry.Automatic
            : EmailEntry.Person;
    }

    // RFC 3834: a keyword, then optional parameters and comments.
    private static string? Keyword(string? value) =>
        value?.Trim().Split([' ', '\t', ';', '('], 2)[0].ToLowerInvariant();

    // RFC 3464: a server says that a message did not arrive.
    private static bool IsReport(EmailPart? message) =>
        EmailMime.Find(message, "Content-Type") is { } type
        && type.TrimStart().StartsWith("multipart/report", StringComparison.OrdinalIgnoreCase)
        && type.Contains("delivery-status", StringComparison.OrdinalIgnoreCase);

    // The report names what happened for each recipient. While nothing failed the server still tries, so the message may arrive
    // yet. A report that is not at hand says it in its subject.
    public static bool IsDelay(EmailPart? message)
    {
        var status = Parts(message, 0)
            .Where(part =>
                string.Equals(part.MimeType, "message/delivery-status", StringComparison.OrdinalIgnoreCase)
            )
            .SelectMany(part => Parts(part, 0))
            .Select(part => Encoding.UTF8.GetString(EmailMime.Decode(part.Body?.Data) ?? []));
        var actions = Actions()
            .Matches(string.Join('\n', status))
            .Select(match => match.Groups[1].Value.ToLowerInvariant())
            .ToArray();
        return actions.Length > 0
            ? !actions.Contains("failed")
            : EmailMime.Find(message, "Subject")?.Contains("delay", StringComparison.OrdinalIgnoreCase)
                == true;
    }

    private static IEnumerable<EmailPart> Parts(EmailPart? part, int depth) =>
        part == null || depth > MaxDepth
            ? []
            : (part.Parts ?? []).SelectMany(child => Parts(child, depth + 1)).Prepend(part);
}
