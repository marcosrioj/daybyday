using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Models.Messages.Dtos.Conversation;

// Sends exactly one of a saved Draft and a new Email. Approval is the one of a preview, and then only what the preview showed
// goes out. A text message always needs it. With Preview nothing is saved or sent, and the answer shows the email and its
// approval. A draft has its preview already.
public sealed record MessageComposeRequestDto(
    EmailSendRequestDto? Email = null,
    MessageRefDto? Draft = null,
    string? Approval = null,
    bool Preview = false
);
