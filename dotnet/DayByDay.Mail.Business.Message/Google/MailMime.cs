using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Mail.Business.Message.Google;

// Build plain-text RFC 5322 messages and read bounded text from Gmail's parsed MIME tree.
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

    public static string Build(
        string from,
        string[] to,
        string[] cc,
        string[] bcc,
        string subject,
        string body
    )
    {
        var text = new StringBuilder();
        text.Append("From: ").Append(from).Append("\r\n");
        text.Append("To: ").Append(string.Join(", ", to)).Append("\r\n");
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
        text.Append("MIME-Version: 1.0\r\n");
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
        return Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(text.ToString()));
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

    public static string? Find(GoogleMail.Part? part, string name) =>
        part
            ?.Headers?.FirstOrDefault(header => header.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?.Value;

    // Prefer the first inline text/plain part. Fall back to visible text from HTML.
    public static string Text(GoogleMail.Part? payload, int limit)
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

    private static string? First(GoogleMail.Part? part, string type, int depth)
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
}
