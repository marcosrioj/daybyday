using System.Net.Mail;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;

namespace DayByDay.Mail.Business.Message.Sync;

// Mail that a system sent by itself. A calendar announces each new event by email, so an event made from such a message
// brought another announcement and another event. This rule is fixed and runs before the model, which let some through.
internal static class AutomaticMail
{
    // The addresses that Google Calendar documents for its notices. They write to mailboxes of every provider.
    private static readonly string[] Calendars =
    [
        "calendar-notification@google.com",
        "noreply-calendar-sync@google.com",
    ];

    public static bool Is(MailPart? message) =>
        MailMime.Find(message, "List-Id") != null
        || Generated(MailMime.Find(message, "Auto-Submitted"))
        // A calendar may put the organizer in From and name itself in Sender.
        || Calendars.Contains(Address(MailMime.Find(message, "From")))
        || Calendars.Contains(Address(MailMime.Find(message, "Sender")));

    // RFC 3834: a keyword, then optional parameters and comments. Every keyword but "no" means that no person sent it.
    private static bool Generated(string? value) =>
        value != null
        && !value.Trim().Split([' ', '\t', ';', '('], 2)[0].Equals("no", StringComparison.OrdinalIgnoreCase);

    // The address inside a header such as "Ana <ana@example.com>", or null when it holds none.
    public static string? Address(string? header) =>
        MailAddress.TryCreate(header, out var address) ? address.Address.ToLowerInvariant() : null;
}
