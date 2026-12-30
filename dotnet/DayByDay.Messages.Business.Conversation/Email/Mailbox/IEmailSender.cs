namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// Sends messages.
internal interface IEmailSender : IEmailProvider
{
    // Sends the RFC 822 bytes once, in the conversation when one is named. A lost answer is email_send_unconfirmed and is
    // never sent again.
    Task<EmailSent> Send(string token, byte[] message, CancellationToken ct, string? threadId = null);

    // The sent message that carries this reference in its EmailMime.Reference header, or null when the mailbox has none
    // since then. It tells what became of a message whose answer was lost.
    Task<EmailItem?> FindSent(string token, string reference, DateTimeOffset since, CancellationToken ct);
}
