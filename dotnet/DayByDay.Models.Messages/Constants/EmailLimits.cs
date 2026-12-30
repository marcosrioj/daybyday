namespace DayByDay.Models.Messages.Constants;

// Shared by validation, the REST route and the MCP body check.
public static class EmailLimits
{
    // The highest limits an admin can set for the files of one message. ENV_MAIL_FILES and ENV_MAIL_FILES_MIB hold the
    // limits that apply.
    public const int MaxAttachments = 50;

    // Gmail allows 25 MB per message for personal accounts. Base64 in the message adds more than a third.
    public const int MaxAttachmentBytes = 17 * 1024 * 1024;

    // One file read from a message.
    public const int MaxReadBytes = 10 * 1024 * 1024;

    // A send request carries new files as base64 or escaped JSON text, plus the message itself. Saved files are only
    // named, so they do not count here.
    public const int MaxRequestBytes = 16 * 1024 * 1024;

    // Search and draft pages.
    public const int MaxPage = 50;

    // Drafts of one user that are saved here.
    public const int MaxDrafts = 500;

    // Messages changed together by messages_modify.
    public const int MaxModifyMessages = 100;

    // A single message returns up to this many characters of text. A conversation returns its newest
    // messages, each with a shorter bound, so that one response stays readable.
    public const int MaxMessageText = 50_000;
    public const int MaxThreadMessages = 20;
    public const int MaxThreadMessageText = 8_000;
}
