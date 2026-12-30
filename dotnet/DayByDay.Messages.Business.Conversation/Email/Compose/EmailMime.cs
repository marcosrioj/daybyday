using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// Build plain-text RFC 5322 messages with optional attachments and read bounded text from a provider's parsed MIME tree.
internal static partial class EmailMime
{
    private const int MaxDepth = 8;

    // A header that mail programs keep and never show. It holds the ID of the message here, so a sent message is recognized
    // in the mailbox whatever Message-ID the provider gives it.
    public const string Reference = "X-Entity-Ref-ID";

    // Stand for the ends of a quoted part while HTML becomes text. No message can hold them.
    private const char QuoteStart = '\u0001';
    private const char QuoteEnd = '\u0002';

    [GeneratedRegex(@"(?is)<(script|style|head)\b.*?</\1\s*>")]
    private static partial Regex Hidden();

    [GeneratedRegex(@"(?is)<br\s*/?>|</(p|div|li|tr|h[1-6])\s*>")]
    private static partial Regex Breaks();

    [GeneratedRegex(@"(?is)<(/?)blockquote\b[^>]*>")]
    private static partial Regex Quotes();

    [GeneratedRegex(@"(?s)<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"[ \t\f\v]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex Blank();

    // RFC 2231 continuations keep each encoded parameter line within 78 characters, prefix included.
    private const int ParameterChunk = 54;

    // The same email always gives the same bytes, so what is sent can be compared with what was approved. Id is the message
    // here, and headers holds only addresses, Message-IDs and a subject that were checked before.
    public static byte[] Build(
        Guid id,
        EmailHeaders headers,
        string body,
        IReadOnlyList<EmailRules.Attachment> attachments
    )
    {
        var text = new StringBuilder();
        text.Append("From: ").Append(headers.Sender).Append("\r\n");
        // A draft may not have recipients yet. Every message that is sent has at least one.
        if (headers.To.Length > 0)
        {
            text.Append("To: ").Append(string.Join(", ", headers.To)).Append("\r\n");
        }
        if (headers.Cc.Length > 0)
        {
            text.Append("Cc: ").Append(string.Join(", ", headers.Cc)).Append("\r\n");
        }
        if (headers.Bcc.Length > 0)
        {
            // Gmail removes Bcc from the delivered copy and keeps it on the sender's message.
            text.Append("Bcc: ").Append(string.Join(", ", headers.Bcc)).Append("\r\n");
        }
        text.Append("Subject: ").Append(Header(headers.Subject)).Append("\r\n");
        var answered = headers.References.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (answered.Length > 0)
        {
            text.Append("In-Reply-To: <").Append(answered[^1]).Append(">\r\n");
            text.Append("References: <").Append(string.Join("> <", answered)).Append(">\r\n");
        }
        text.Append(Reference).Append(": ").Append(id.ToString("N")).Append("\r\n");
        text.Append("MIME-Version: 1.0\r\n");
        if (attachments.Count == 0)
        {
            Plain(text, body);
            return Encoding.UTF8.GetBytes(text.ToString());
        }
        // Base64 never contains "-", so the boundary cannot occur inside any part.
        var boundary = "part-" + id.ToString("N");
        text.Append("Content-Type: multipart/mixed;\r\n boundary=\"").Append(boundary).Append("\"\r\n\r\n");
        text.Append("--").Append(boundary).Append("\r\n");
        Plain(text, body);
        foreach (var attachment in attachments)
        {
            text.Append("--").Append(boundary).Append("\r\n");
            text.Append("Content-Type: ").Append(attachment.ContentType);
            if (attachment.Text && attachment.ContentType.StartsWith("text/", StringComparison.Ordinal))
            {
                text.Append("; charset=\"UTF-8\"");
            }
            text.Append(';').Append(Parameter("name", attachment.FileName)).Append("\r\n");
            text.Append("Content-Disposition: attachment;")
                .Append(Parameter("filename", attachment.FileName))
                .Append("\r\n");
            text.Append("Content-Transfer-Encoding: base64\r\n\r\n");
            text.Append(Convert.ToBase64String(attachment.Data, Base64FormattingOptions.InsertLineBreaks));
            text.Append("\r\n");
        }
        text.Append("--").Append(boundary).Append("--\r\n");
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static void Plain(StringBuilder text, string body)
    {
        text.Append("Content-Type: text/plain; charset=\"UTF-8\"\r\n");
        text.Append("Content-Transfer-Encoding: base64\r\n\r\n");
        var canonical = body.ReplaceLineEndings("\r\n");
        text.Append(
            Convert.ToBase64String(
                Encoding.UTF8.GetBytes(canonical),
                Base64FormattingOptions.InsertLineBreaks
            )
        );
        text.Append("\r\n");
    }

    // Each parameter starts on a folded line. ASCII names stay quoted. Other names use RFC 2231 percent-encoding
    // in continuations that never split a %XX sequence. The rules reject quotes and backslashes in names.
    internal static string Parameter(string key, string value)
    {
        if (value.All(c => c is >= ' ' and <= '~'))
        {
            return $"\r\n {key}=\"{value}\"";
        }
        var chunks = new List<string>();
        var chunk = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            var c = (char)b;
            var piece =
                char.IsAsciiLetterOrDigit(c)
                || c is '!' or '#' or '$' or '&' or '+' or '-' or '.' or '^' or '_'
                    ? c.ToString()
                    : "%" + b.ToString("X2", CultureInfo.InvariantCulture);
            if (chunk.Length + piece.Length > ParameterChunk)
            {
                chunks.Add(chunk.ToString());
                chunk.Clear();
            }
            chunk.Append(piece);
        }
        chunks.Add(chunk.ToString());
        if (chunks.Count == 1)
        {
            return $"\r\n {key}*=UTF-8''{chunks[0]}";
        }
        return string.Join(
            ';',
            chunks.Select((part, index) => $"\r\n {key}*{index}*=" + (index == 0 ? "UTF-8''" : "") + part)
        );
    }

    // Encode non-ASCII text as folded RFC 2047 words without splitting a character.
    internal static string Header(string value)
    {
        if (value.All(c => c is >= ' ' and <= '~'))
        {
            return value;
        }
        var words = new List<string>();
        var chunk = new StringBuilder();
        var elements = StringInfo.GetTextElementEnumerator(value);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            // 39 bytes keep each folded line within 76 characters, including "Subject: ".
            if (Encoding.UTF8.GetByteCount(chunk + element) > 39 && chunk.Length > 0)
            {
                words.Add(Word(chunk.ToString()));
                chunk.Clear();
            }
            chunk.Append(element);
        }
        if (chunk.Length > 0)
        {
            words.Add(Word(chunk.ToString()));
        }
        return string.Join("\r\n ", words);
    }

    private static string Word(string text) =>
        $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}?=";

    // The bare address of a header such as "Ana <ana@example.com>" in lower case, or null when it holds none or several.
    public static string? Address(string? header) =>
        MailAddress.TryCreate(header, out var address) ? address.Address.ToLowerInvariant() : null;

    public static string? Find(EmailPart? part, string name) =>
        part
            ?.Headers?.FirstOrDefault(header => header.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?.Value;

    // Prefer the first inline text/plain part. Fall back to visible text from HTML.
    public static string Text(EmailPart? payload, int limit)
    {
        var plain = First(payload, "text/plain", 0);
        if (plain != null)
        {
            return Bound(plain, limit);
        }
        var html = First(payload, "text/html", 0);
        if (html == null)
        {
            return "";
        }
        var visible = Hidden().Replace(html, " ").Replace(QuoteStart, ' ').Replace(QuoteEnd, ' ');
        visible = Quotes()
            .Replace(visible, tag => tag.Groups[1].Length == 0 ? $"\n{QuoteStart}" : $"{QuoteEnd}\n");
        visible = Breaks().Replace(visible, "\n");
        visible = WebUtility.HtmlDecode(Tags().Replace(visible, " "));
        return Bound(Quote(visible), limit);
    }

    // What an HTML message quotes gets the same mark that a text message uses, so both read the same.
    private static string Quote(string text)
    {
        if (!text.Contains(QuoteStart))
        {
            return text;
        }
        var depth = 0;
        var lines = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            depth += line.Count(c => c == QuoteStart);
            var plain = line.Replace(QuoteStart, ' ').Replace(QuoteEnd, ' ');
            lines.Add(depth > 0 ? "> " + plain.Trim() : plain);
            depth = Math.Max(0, depth - line.Count(c => c == QuoteEnd));
        }
        return string.Join('\n', lines);
    }

    // Where people join the meeting that an email is about. A link in HTML is in its markup and not in the visible text.
    public static string? MeetingLink(EmailPart? payload) =>
        MeetingLinks.Find(First(payload, "text/plain", 0), First(payload, "text/html", 0));

    private static string? First(EmailPart? part, string type, int depth)
    {
        if (part == null || depth > MaxDepth)
        {
            return null;
        }
        if (
            string.Equals(part.MimeType, type, StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrEmpty(part.Filename)
            && part.Body?.Data is { Length: > 0 } data
        )
        {
            try
            {
                return Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(data));
            }
            catch (FormatException)
            {
                return null;
            }
        }
        foreach (var child in part.Parts ?? [])
        {
            if (First(child, type, depth + 1) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    private static string Bound(string text, int limit)
    {
        var lines = text.ReplaceLineEndings("\n")
            .Split('\n')
            .Select(line => Spaces().Replace(line, " ").Trim());
        var compact = Blank().Replace(string.Join('\n', lines), "\n\n").Trim();
        compact = new string(compact.Where(c => !char.IsControl(c) || c == '\n').ToArray());
        if (compact.Length <= limit)
        {
            return compact;
        }
        var end = char.IsHighSurrogate(compact[limit - 1]) ? limit - 1 : limit;
        return compact[..end] + "\n[truncated]";
    }

    // The bytes of a base64url body, or null when it is not one.
    public static byte[]? Decode(string? data)
    {
        if (data == null)
        {
            return null;
        }
        try
        {
            return Base64UrlEncoder.DecodeBytes(data.TrimEnd('='));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
