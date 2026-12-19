namespace DayByDay.Models.Mail.Constants;

// Shared by validation, the REST route and the MCP body check.
public static class MailLimits
{
    public const int MaxAttachments = 10;

    // Gmail allows 25 MB per message for personal accounts. Base64 in the message adds about a third.
    public const int MaxAttachmentBytes = 10 * 1024 * 1024;

    // A send request carries attachments as base64 or escaped JSON text, plus the message itself.
    public const int MaxRequestBytes = 16 * 1024 * 1024;

    // Search and draft pages.
    public const int MaxPage = 50;

    // Messages changed together by mail_modify.
    public const int MaxModifyMessages = 100;

    // A single message returns up to this many characters of text. A conversation returns its newest
    // messages, each with a shorter bound, so that one response stays readable.
    public const int MaxMessageText = 50_000;
    public const int MaxThreadMessages = 20;
    public const int MaxThreadMessageText = 8_000;
}
