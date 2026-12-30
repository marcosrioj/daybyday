namespace DayByDay.Models.Messages.Dtos.Email;

// How an email is answered. The recipients come from the message: Reply-To or the sender, and with ReplyAll everybody else in
// To and Cc. Cc and Bcc add more. Quote puts the original text below the answer.
public sealed record EmailReplyOptionsDto(
    bool ReplyAll = false,
    bool Quote = true,
    string[]? Cc = null,
    string[]? Bcc = null,
    EmailAttachmentDto[]? Attachments = null
);
