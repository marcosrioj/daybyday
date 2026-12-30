using System.Globalization;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Messages.Business.Conversation.Email.Projections;

// Map Gmail resources to bounded read contracts. Header text is kept on one line and shortened.
internal static class EmailProjection
{
    private const int MaxDepth = 8;
    private const int MaxHeader = 4_000;

    // Text types returned as text when they are valid UTF-8. Any other file is returned as base64.
    private static readonly string[] TextTypes =
    [
        "application/json",
        "application/xml",
        "application/ics",
        "application/csv",
    ];

    public static EmailSummaryDto Summary(EmailItem message) =>
        new(
            message.Id,
            message.ThreadId,
            message.LabelIds ?? [],
            Header(message, "From"),
            Header(message, "To"),
            Header(message, "Subject"),
            Date(message),
            Snippet(message),
            Has(message, "UNREAD"),
            Has(message, "STARRED")
        );

    // Where a record made from this message came from. The sorting of new mail and an assistant answer the same pair, so
    // they never make two records of one message. A message without a Message-ID is known by its ID in the mailbox.
    private static MessageOriginDto Origin(IEmailProvider provider, EmailItem message) =>
        new(provider.Source, EmailCompose.MessageId(message.Payload) ?? message.Id);

    // Saved is the same message here, or null.
    public static EmailMessageDto Message(
        IEmailProvider provider,
        EmailItem message,
        int limit,
        Guid? saved
    ) =>
        new(
            message.Id,
            message.ThreadId,
            saved,
            message.LabelIds ?? [],
            Header(message, "From"),
            Header(message, "To"),
            Header(message, "Cc"),
            Header(message, "Bcc"),
            Header(message, "Reply-To"),
            Header(message, "Subject"),
            Date(message),
            Snippet(message),
            Has(message, "UNREAD"),
            Has(message, "STARRED"),
            EmailMime.Text(message.Payload, limit),
            AttachmentParts(message.Payload)
                .Select(part => new EmailAttachmentInfoDto(
                    part.PartId!,
                    part.Filename!,
                    ContentType(part),
                    part.Body!.Size
                ))
                .ToArray(),
            Origin(provider, message)
        );

    public static EmailLabelDto Label(EmailLabel label) =>
        new(
            label.Id,
            label.Name,
            label.Type == "system" ? "system" : "user",
            label.LabelListVisibility,
            label.MessageListVisibility,
            label.Color?.BackgroundColor,
            label.Color?.TextColor
        );

    // Parts that carry a named file, in message order. Inline text bodies have no file name.
    public static IEnumerable<EmailPart> AttachmentParts(EmailPart? payload)
    {
        var result = new List<EmailPart>();
        void Walk(EmailPart? part, int depth)
        {
            if (part == null || depth > MaxDepth)
            {
                return;
            }
            if (
                !string.IsNullOrEmpty(part.Filename)
                && part.PartId != null
                && part.Body is { } body
                && (body.AttachmentId != null || body.Data != null)
            )
            {
                result.Add(part);
            }
            foreach (var child in part.Parts ?? [])
            {
                Walk(child, depth + 1);
            }
        }
        Walk(payload, 0);
        return result;
    }

    // Small files arrive inline. Larger ones need the attachment ID from this read of the message.
    public static async Task<byte[]> Content(
        IEmailReader provider,
        string token,
        string messageId,
        EmailPart part,
        CancellationToken ct
    ) =>
        part.Body!.Data is { } inline
            ? EmailMime.Decode(inline) ?? throw new ApiErrorException("email_unavailable", 502)
            : await provider.Attachment(token, messageId, part.Body.AttachmentId!, ct);

    public static string ContentType(EmailPart part)
    {
        var type = part.MimeType?.Trim().ToLowerInvariant() ?? "";
        return
            type.Length is > 2 and <= 127
            && type.Count(c => c == '/') == 1
            && type.All(c => c > ' ' && c < 127)
            ? type
            : "application/octet-stream";
    }

    // UTF-8 text stays readable for the assistant. Anything else, or invalid UTF-8, is base64.
    public static (string? Text, string? Base64) Encode(string contentType, byte[] data)
    {
        if (contentType.StartsWith("text/", StringComparison.Ordinal) || TextTypes.Contains(contentType))
        {
            try
            {
                var text = new UTF8Encoding(false, true).GetString(data);
                if (!text.Contains('\0'))
                {
                    return (text, null);
                }
            }
            catch (DecoderFallbackException) { }
        }
        return (null, Convert.ToBase64String(data));
    }

    public static DateTimeOffset? Date(EmailItem message) =>
        long.TryParse(message.InternalDate, NumberStyles.None, CultureInfo.InvariantCulture, out var ms)
        && ms is > 0 and < 253_402_300_800_000
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
            : null;

    public static string? Header(EmailItem message, string name)
    {
        var value = EmailCompose.Line(EmailMime.Find(message.Payload, name));
        return value is { Length: > MaxHeader } ? value[..MaxHeader] : value;
    }

    private static string Snippet(EmailItem message) =>
        EmailCompose.Line(System.Net.WebUtility.HtmlDecode(message.Snippet ?? "")) ?? "";

    private static bool Has(EmailItem message, string label) =>
        message.LabelIds?.Contains(label, StringComparer.Ordinal) == true;
}
