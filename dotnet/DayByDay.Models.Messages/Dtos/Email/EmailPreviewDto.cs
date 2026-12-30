using DayByDay.Models.Messages.Dtos.Conversation;

namespace DayByDay.Models.Messages.Dtos.Email;

// The exact email that would go out. Bcc is shown to its sender only. Quotes says that the message it answers follows the
// text. Approval names exactly this email. Problem says why it cannot be sent now, or is null.
public sealed record EmailPreviewDto(
    MessageAccountDto Account,
    string From,
    string[] To,
    string[] Cc,
    string[] Bcc,
    string Subject,
    string Text,
    bool Quotes,
    EmailPreviewFileDto[] Files,
    string Approval,
    string? Problem
);
