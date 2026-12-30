using System.Globalization;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Email.Receive;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// Derive replies and forwards from a message read at Gmail. Header text from Gmail is untrusted: only bare
// addresses, Message-ID tokens and single-line text ever reach the new message's headers.
internal static partial class EmailCompose
{
    // Long enough for the original subject plus a prefix, well within RFC 5322's 998-character line.
    private const int MaxDerivedSubject = 900;
    private const int MaxReferences = 20;

    [GeneratedRegex(@"<[^<>\s""\\]{1,250}>")]
    private static partial Regex MessageReference();

    [GeneratedRegex(@"\A\s*re\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex ReplyPrefix();

    [GeneratedRegex(@"\A\s*fwd?\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex ForwardPrefix();

    // Bare addresses from a header such as "Name <name@example.com>, other@example.com".
    // Anything that does not parse as a plain address is dropped.
    public static string[] Addresses(string? header) =>
        People(header).Select(person => person.Address).ToArray();

    // The same with the names that stand beside the addresses.
    public static MailAddress[] People(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return [];
        }
        var found = new List<MailAddress>();
        try
        {
            var list = new MailAddressCollection();
            list.Add(header.ReplaceLineEndings(" "));
            found.AddRange(list);
        }
        catch (FormatException)
        {
            foreach (var piece in header.Split(',', StringSplitOptions.TrimEntries))
            {
                if (MailAddress.TryCreate(piece, out var address))
                {
                    found.Add(address);
                }
            }
        }
        return
        [
            .. found
                .Where(person => EmailRules.IsAddress(person.Address))
                .DistinctBy(person => person.Address, StringComparer.OrdinalIgnoreCase),
        ];
    }

    // Reply to Reply-To or the sender. A reply to the user's own message goes to its original recipients.
    // Reply all adds the other To and Cc addresses. The user is never a recipient of their own reply.
    public static (string[] To, string[] Cc) Recipients(EmailContent original, string self, bool all)
    {
        var headers = original.Headers;
        var from = Addresses(headers.Sender);
        bool Self(string address) => address.Equals(self, StringComparison.OrdinalIgnoreCase);
        var own = from.Length > 0 && from.All(Self);

        var to = new List<string>(
            own ? headers.To
            : headers.ReplyTo.Length > 0 ? headers.ReplyTo
            : from
        );
        var cc = new List<string>(own ? headers.Cc : []);
        if (all && !own)
        {
            to.AddRange(headers.To);
            cc.AddRange(headers.Cc);
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] Keep(IEnumerable<string> values) =>
            values.Where(value => !Self(value) && seen.Add(value)).ToArray();
        var toList = Keep(to);
        return (toList, Keep(cc));
    }

    public static string ReplySubject(EmailContent original) => Subject("Re", original.Headers.Subject);

    public static string ForwardSubject(EmailContent original) => Subject("Fwd", original.Headers.Subject);

    // The user's text, then the original message quoted line by line as most mail clients do.
    public static string Quote(string body, EmailContent original)
    {
        var quoted = new StringBuilder(body);
        quoted.Append(body.Length == 0 ? "" : "\n\n");
        quoted
            .Append("On ")
            .Append(When(original))
            .Append(", ")
            .Append(original.Headers.Sender.Length == 0 ? "the sender" : original.Headers.Sender)
            .Append(" wrote:\n");
        foreach (var line in original.Text.Split('\n'))
        {
            quoted.Append(line.Length == 0 ? ">" : "> " + line).Append('\n');
        }
        return quoted.ToString();
    }

    // The user's note, then the original headers and text, in the layout Gmail uses for forwards.
    public static string Forwarded(string body, EmailContent original)
    {
        var headers = original.Headers;
        var text = new StringBuilder(body);
        text.Append(body.Length == 0 ? "" : "\n\n");
        text.Append("---------- Forwarded message ---------\n");
        void Add(string name, string value)
        {
            if (value.Length > 0)
            {
                text.Append(name).Append(": ").Append(value).Append('\n');
            }
        }
        Add("From", headers.Sender);
        Add("Date", When(original));
        Add("Subject", headers.Subject);
        Add("To", string.Join(", ", headers.To));
        Add("Cc", string.Join(", ", headers.Cc));
        text.Append('\n').Append(original.Text).Append('\n');
        return text.ToString();
    }

    private static string When(EmailContent original) =>
        original.Date
        ?? original.Utc?.UtcDateTime.ToString("ddd, d MMM yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)
        ?? "an earlier date";

    // The IDs that an answer to this message names, oldest first.
    public static string Answers(EmailContent original) =>
        original.Headers.Id.Length == 0
            ? ""
            : string.Join(
                ' ',
                original
                    .Headers.References.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Where(id => id != original.Headers.Id)
                    .Append(original.Headers.Id)
                    .TakeLast(MaxReferences)
            );

    // Copy the original files. The bound applies to everything sent with the message.
    public static async Task<EmailRules.Attachment[]> Files(
        IEmailReader provider,
        string token,
        EmailItem original,
        EmailFiles.Limits limits,
        long budget,
        CancellationToken ct
    )
    {
        var files = new List<EmailRules.Attachment>();
        foreach (var part in EmailProjection.AttachmentParts(original.Payload))
        {
            if (files.Count == limits.Files || part.Body!.Size > budget)
            {
                throw limits.Exceeded();
            }
            var file = await File(provider, token, original.Id, part, ct);
            budget -= file.Data.Length;
            if (budget < 0)
            {
                throw limits.Exceeded();
            }
            files.Add(file);
        }
        return files.ToArray();
    }

    // One file of a message, with a name that is safe to send again.
    public static async Task<EmailRules.Attachment> File(
        IEmailReader provider,
        string token,
        string messageId,
        EmailPart part,
        CancellationToken ct
    ) =>
        new(
            SafeName(part.Filename!),
            EmailProjection.ContentType(part),
            await EmailProjection.Content(provider, token, messageId, part, ct),
            Text: false
        );

    // The Message-ID without its angle brackets. Every provider has one, and every copy of a message keeps it.
    public static string? MessageId(EmailPart? payload) =>
        MessageReference().Match(EmailMime.Find(payload, "Message-ID") ?? "") is { Success: true } id
            ? id.Value[1..^1]
            : null;

    // The Message-IDs of a header without their angle brackets, in its order and each one once.
    public static string[] Ids(string? header) =>
        [
            .. MessageReference()
                .Matches(header ?? "")
                .Select(match => match.Value[1..^1])
                .Distinct(StringComparer.Ordinal)
                .TakeLast(MaxReferences),
        ];

    private static string Subject(string prefix, string original)
    {
        var subject = Line(original) ?? "";
        if (!(prefix == "Re" ? ReplyPrefix() : ForwardPrefix()).IsMatch(subject))
        {
            subject = subject.Length == 0 ? prefix + ":" : $"{prefix}: {subject}";
        }
        return subject.Length > MaxDerivedSubject ? subject[..MaxDerivedSubject] : subject;
    }

    // One line of header text without control characters, or null when empty.
    internal static string? Line(string? value)
    {
        if (value == null)
        {
            return null;
        }
        var line = new string(value.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return line.Length == 0 ? null : line;
    }

    // A file name from Gmail made safe for a MIME parameter, keeping its extension.
    internal static string SafeName(string name)
    {
        var safe = new string(
            name.Select(c => char.IsControl(c) || c is '/' or '\\' or '"' ? '_' : c).ToArray()
        )
            .Trim()
            .TrimEnd('.');
        if (safe.Length > EmailRules.MaxFileName)
        {
            var extension = Path.GetExtension(safe);
            safe = safe[..(EmailRules.MaxFileName - extension.Length)] + extension;
        }
        return safe.Length == 0 ? "attachment" : safe;
    }
}
