using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Mail.Business.Message.Compose;

// Build plain-text RFC 5322 messages with optional attachments and read bounded text from a provider's parsed MIME tree.
internal static partial class MailMime
{
    private const int MaxDepth = 8;

    [GeneratedRegex(@"(?is)<(script|style|head)\b.*?</\1\s*>")]
    private static partial Regex Hidden();

    [GeneratedRegex(@"(?is)<br\s*/?>|</(p|div|li|tr|h[1-6])\s*>")]
    private static partial Regex Breaks();

    [GeneratedRegex(@"(?s)<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"[ \t\f\v]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex Blank();

    // RFC 2231 continuations keep each encoded parameter line within 78 characters, prefix included.
    private const int ParameterChunk = 54;

    public static byte[] Build(
        string from,
        string[] to,
        string[] cc,
        string[] bcc,
        string subject,
        string body,
        MailRules.Attachment[] attachments,
        IReadOnlyList<KeyValuePair<string, string>>? headers = null
    )
    {
        var text = new StringBuilder();
        text.Append("From: ").Append(from).Append("\r\n");
        // A draft may not have recipients yet. Every message sent directly has at least one.
        if (to.Length > 0)
        {
            text.Append("To: ").Append(string.Join(", ", to)).Append("\r\n");
        }
        if (cc.Length > 0)
        {
            text.Append("Cc: ").Append(string.Join(", ", cc)).Append("\r\n");
        }
        if (bcc.Length > 0)
        {
            // Gmail removes Bcc from the delivered copy and keeps it on the sender's message.
            text.Append("Bcc: ").Append(string.Join(", ", bcc)).Append("\r\n");
        }
        text.Append("Subject: ").Append(Header(subject)).Append("\r\n");
        // In-Reply-To and References carry only Message-ID tokens checked by MailCompose.
        foreach (var (name, value) in headers ?? [])
        {
            text.Append(name).Append(": ").Append(value).Append("\r\n");
        }
        text.Append("MIME-Version: 1.0\r\n");
        if (attachments.Length == 0)
        {
            Plain(text, body);
            return Encoding.UTF8.GetBytes(text.ToString());
        }
        // Base64 never contains "-", so the boundary cannot occur inside any part.
        var boundary = "daybyday-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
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

    public static string? Find(MailPart? part, string name) =>
        part
            ?.Headers?.FirstOrDefault(header => header.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?.Value;

    // Prefer the first inline text/plain part. Fall back to visible text from HTML.
    public static string Text(MailPart? payload, int limit)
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
        var visible = Hidden().Replace(html, " ");
        visible = Breaks().Replace(visible, "\n");
        visible = WebUtility.HtmlDecode(Tags().Replace(visible, " "));
        return Bound(visible, limit);
    }

    // Where people join the meeting that an email is about. A link in HTML is in its markup and not in the visible text.
    public static string? MeetingLink(MailPart? payload) =>
        MeetingLinks.Find(First(payload, "text/plain", 0), First(payload, "text/html", 0));

    private static string? First(MailPart? part, string type, int depth)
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
