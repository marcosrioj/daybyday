using System.Net.Mail;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Email.Receive;

// Turns a message of a provider into what DayByDay keeps of it. Header text is untrusted: it stays on one line and is cut.
internal static class EmailReading
{
    // More than anybody writes. The mailbox has the rest.
    public const int MaxText = 100_000;
    private const int MaxLine = 1_000;
    private const int MaxAddresses = 200;
    private const int MaxName = 120;

    public static EmailContent Read(IEmailReader provider, EmailItem item)
    {
        var payload = item.Payload;
        var sender = Line(payload, "From");
        var text = EmailMime.Text(payload, MaxText);
        return new(
            new(
                EmailCompose.MessageId(payload) ?? "",
                string.Join(' ', References(payload)),
                Line(payload, "Subject"),
                sender,
                Addresses(payload, "Reply-To"),
                Addresses(payload, "To"),
                Addresses(payload, "Cc"),
                Addresses(payload, "Bcc")
            ),
            text,
            text.Length > MaxText,
            NatureRules.Of(payload),
            provider.Verified(item),
            EmailMime.Address(EmailMime.Find(payload, "From")),
            Name(sender),
            [.. References(payload).Reverse()],
            Guid.TryParseExact(EmailMime.Find(payload, EmailMime.Reference)?.Trim(), "N", out var id)
                ? id
                : null,
            EmailProjection.Date(item),
            [.. EmailProjection.AttachmentParts(payload)],
            (item.LabelIds ?? []).ToHashSet(StringComparer.Ordinal)
        )
        {
            Delayed = NatureRules.IsDelay(payload),
            Date = EmailCompose.Line(EmailMime.Find(payload, "Date")),
            Names = Names(payload),
        };
    }

    // The same from the copy that is saved here, for an email that the mailbox does not have any more.
    public static EmailContent Read(UserKey key, MessageEntry message, EmailEntry row)
    {
        var headers = key.Open(row);
        return new(
            headers,
            key.OpenBody(message.Id, message.Body),
            row.Shortened,
            row.Nature,
            row.Verified,
            EmailMime.Address(headers.Sender),
            Name(headers.Sender),
            [.. headers.References.Split(' ', StringSplitOptions.RemoveEmptyEntries).Reverse()],
            null,
            message.CreatedUtc,
            [],
            new HashSet<string>()
        );
    }

    // What stands for the writer in a From line: their name, or their address without one.
    public static string Writer(string sender) =>
        Name(sender) is { Length: > 0 } name ? name : EmailMime.Address(sender) ?? sender;

    // The name that the writer gave themselves, or nothing.
    private static string Name(string sender) =>
        MailAddress.TryCreate(sender, out var address) ? Name(address) : "";

    private static string Name(MailAddress person) =>
        person.DisplayName[..Math.Min(person.DisplayName.Length, MaxName)];

    private static Dictionary<string, string> Names(EmailPart? payload) =>
        EmailCompose
            .People(EmailMime.Find(payload, "To"))
            .Concat(EmailCompose.People(EmailMime.Find(payload, "Cc")))
            .Concat(EmailCompose.People(EmailMime.Find(payload, "Reply-To")))
            .Where(person => person.DisplayName.Length > 0)
            .Take(MaxAddresses)
            .DistinctBy(person => person.Address, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(person => person.Address, Name, StringComparer.OrdinalIgnoreCase);

    // Oldest first. The message that this one answers is the last of them, also when References leaves it out.
    private static string[] References(EmailPart? payload)
    {
        var answered = EmailCompose.Ids(EmailMime.Find(payload, "In-Reply-To"));
        return
        [
            .. EmailCompose.Ids(EmailMime.Find(payload, "References")).Except(answered),
            .. answered.Take(1),
        ];
    }

    private static string Line(EmailPart? payload, string name)
    {
        var line = EmailCompose.Line(EmailMime.Find(payload, name)) ?? "";
        return line.Length <= MaxLine
            ? line
            : line[..(char.IsHighSurrogate(line[MaxLine - 1]) ? MaxLine - 1 : MaxLine)];
    }

    private static string[] Addresses(EmailPart? payload, string name) =>
        [.. EmailCompose.Addresses(EmailMime.Find(payload, name)).Take(MaxAddresses)];
}
