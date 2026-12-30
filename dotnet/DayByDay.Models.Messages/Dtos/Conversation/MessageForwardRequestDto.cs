using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// Passes an email on with an optional note. IncludeAttachments copies the original files. Preview asks for the message
// without sending it.
public sealed record MessageForwardRequestDto(
    string[] To,
    string Body = "",
    string[]? Cc = null,
    string[]? Bcc = null,
    bool IncludeAttachments = true,
    EmailAttachmentDto[]? Attachments = null,
    string? Approval = null,
    bool Preview = false
);
