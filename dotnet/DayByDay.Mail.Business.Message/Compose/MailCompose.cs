using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Constants;

namespace DayByDay.Mail.Business.Message.Compose;

// Derive replies and forwards from a message read at Gmail. Header text from Gmail is untrusted: only bare
// addresses, Message-ID tokens and single-line text ever reach the new message's headers.
internal static partial class MailCompose
{
    // Long enough for the original subject plus a prefix, well within RFC 5322's 998-character line.
    private const int MaxDerivedSubject = 900;
    private const int MaxReferences = 20;

    // Quoted and forwarded text is the user's own mail, so it may be longer than a typed body.
    internal const int MaxOriginalText = 100_000;

    [GeneratedRegex(@"<[^<>\s""\\]{1,250}>")]
    private static partial Regex MessageReference();

    [GeneratedRegex(@"\A\s*re\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex ReplyPrefix();

    [GeneratedRegex(@"\A\s*fwd?\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex ForwardPrefix();

    public sealed record Reply(
        string[] To,
        string[] Cc,
        string Subject,
        KeyValuePair<string, string>[] Headers
    );

    // Bare addresses from a header such as "Name <name@example.com>, other@example.com".
    // Anything that does not parse as a plain address is dropped.
    public static string[] Addresses(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return [];
        }
        var found = new List<string>();
        try
        {
            var list = new MailAddressCollection();
            list.Add(header.ReplaceLineEndings(" "));
            found.AddRange(list.Select(address => address.Address));
        }
        catch (FormatException)
        {
            foreach (var piece in header.Split(',', StringSplitOptions.TrimEntries))
            {
                if (MailAddress.TryCreate(piece, out var address))
                {
                    found.Add(address.Address);
                }
            }
        }
        return found.Where(MailRules.IsAddress).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    // Reply to Reply-To or the sender. A reply to the user's own message goes to its original recipients.
    // Reply all adds the other To and Cc addresses. The user is never a recipient of their own reply.
    public static Reply ForReply(MailItem original, string self, bool all)
    {
        var payload = original.Payload;
        var from = Addresses(MailMime.Find(payload, "From"));
        var replyTo = Addresses(MailMime.Find(payload, "Reply-To"));
        var originalTo = Addresses(MailMime.Find(payload, "To"));
        var originalCc = Addresses(MailMime.Find(payload, "Cc"));
        bool Self(string address) => address.Equals(self, StringComparison.OrdinalIgnoreCase);
        var own = from.Length > 0 && from.All(Self);

        var to = new List<string>(
            own ? originalTo
            : replyTo.Length > 0 ? replyTo
            : from
        );
        var cc = new List<string>(own ? originalCc : []);
        if (all && !own)
        {
            to.AddRange(originalTo);
            cc.AddRange(originalCc);
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] Keep(IEnumerable<string> values) =>
            values.Where(value => !Self(value) && seen.Add(value)).ToArray();
        var toList = Keep(to);
        var ccList = Keep(cc);
        return new(toList, ccList, Subject("Re", MailMime.Find(payload, "Subject")), Threading(payload));
    }

    public static string ForwardSubject(MailItem original) =>
        Subject("Fwd", MailMime.Find(original.Payload, "Subject"));

    // The user's text, then the original message quoted line by line as most mail clients do.
    public static string Quote(string body, MailItem original)
    {
        var text = MailMime.Text(original.Payload, MaxOriginalText);
        var quoted = new StringBuilder(body);
        quoted.Append(body.Length == 0 ? "" : "\n\n");
        quoted
            .Append("On ")
            .Append(Line(MailMime.Find(original.Payload, "Date")) ?? Date(original))
            .Append(", ")
            .Append(Line(MailMime.Find(original.Payload, "From")) ?? "the sender")
            .Append(" wrote:\n");
        foreach (var line in text.Split('\n'))
        {
            quoted.Append(line.Length == 0 ? ">" : "> " + line).Append('\n');
        }
        return quoted.ToString();
    }

    // The user's note, then the original headers and text, in the layout Gmail uses for forwards.
    public static string Forwarded(string body, MailItem original)
    {
        var payload = original.Payload;
        var text = new StringBuilder(body);
        text.Append(body.Length == 0 ? "" : "\n\n");
        text.Append("---------- Forwarded message ---------\n");
        void Add(string name)
        {
            if (Line(MailMime.Find(payload, name)) is { } value)
            {
                text.Append(name).Append(": ").Append(value).Append('\n');
            }
        }
        Add("From");
        text.Append("Date: ").Append(Line(MailMime.Find(payload, "Date")) ?? Date(original)).Append('\n');
        Add("Subject");
        Add("To");
        Add("Cc");
        text.Append('\n').Append(MailMime.Text(payload, MaxOriginalText)).Append('\n');
        return text.ToString();
    }

    // Copy the original files. The bound applies to everything sent with the message.
    public static async Task<MailRules.Attachment[]> Files(
        IMailProvider provider,
        string token,
        MailItem original,
        long budget,
        CancellationToken ct
    )
    {
        var files = new List<MailRules.Attachment>();
        foreach (var part in MailProjection.AttachmentParts(original.Payload))
        {
            if (files.Count == MailLimits.MaxAttachments || part.Body!.Size > budget)
            {
                throw MailRules.TooLarge();
            }
            var file = await File(provider, token, original.Id, part, ct);
            budget -= file.Data.Length;
            if (budget < 0)
            {
                throw MailRules.TooLarge();
            }
            files.Add(file);
        }
        return files.ToArray();
    }

    // One file of a message, with a name that is safe to send again.
    public static async Task<MailRules.Attachment> File(
        IMailProvider provider,
        string token,
        string messageId,
        MailPart part,
        CancellationToken ct
    ) =>
        new(
            SafeName(part.Filename!),
            MailProjection.ContentType(part),
            await MailProjection.Content(provider, token, messageId, part, ct),
            Text: false
        );

    // The Message-ID without its angle brackets. Every provider has one, and every copy of a message keeps it.
    public static string? MessageId(MailPart? payload) =>
        MessageReference().Match(MailMime.Find(payload, "Message-ID") ?? "") is { Success: true } id
            ? id.Value[1..^1]
            : null;

    // Keep In-Reply-To and References on a reply so that Gmail and other clients join the conversation.
    public static KeyValuePair<string, string>[] Threading(MailPart? payload)
    {
        var id = MessageReference().Match(MailMime.Find(payload, "Message-ID") ?? "");
        if (!id.Success)
        {
            return [];
        }
        var references = MessageReference()
            .Matches(MailMime.Find(payload, "References") ?? "")
            .Select(match => match.Value)
            .Where(value => value != id.Value)
            .Append(id.Value)
            .TakeLast(MaxReferences);
        return [new("In-Reply-To", id.Value), new("References", string.Join(' ', references))];
    }

    // An edited reply draft keeps the In-Reply-To and References it already had.
    public static KeyValuePair<string, string>[] KeepThreading(MailPart? payload)
    {
        var reply = MessageReference().Match(MailMime.Find(payload, "In-Reply-To") ?? "");
        if (!reply.Success)
        {
            return [];
        }
        var references = MessageReference()
            .Matches(MailMime.Find(payload, "References") ?? "")
            .Select(match => match.Value)
            .TakeLast(MaxReferences)
            .ToArray();
        return
        [
            new("In-Reply-To", reply.Value),
            new("References", references.Length == 0 ? reply.Value : string.Join(' ', references)),
        ];
    }

    private static string Subject(string prefix, string? original)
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
        if (safe.Length > MailRules.MaxFileName)
        {
            var extension = Path.GetExtension(safe);
            safe = safe[..(MailRules.MaxFileName - extension.Length)] + extension;
        }
        return safe.Length == 0 ? "attachment" : safe;
    }

    private static string Date(MailItem message) =>
        MailProjection
            .Date(message)
            ?.ToString("ddd, d MMM yyyy HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture)
        ?? "an earlier date";
}
