namespace DayByDay.Models.Mail.Constants;

// Shared by validation, the REST route and the MCP body check.
public static class MailLimits
{
    public const int MaxAttachments = 10;

    // Gmail allows 25 MB per message for personal accounts. Base64 in the message adds about a third.
    public const int MaxAttachmentBytes = 10 * 1024 * 1024;

    // A send request carries attachments as base64 or escaped JSON text, plus the message itself.
    public const int MaxRequestBytes = 16 * 1024 * 1024;
}
