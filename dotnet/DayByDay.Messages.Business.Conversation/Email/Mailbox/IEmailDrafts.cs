namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// Keeps drafts in the mailbox, where the user also finds them with their own mail program.
internal interface IEmailDrafts : IEmailProvider
{
    Task<EmailIdPage> Drafts(string token, string? query, string? page, int limit, CancellationToken ct);
    Task<EmailDraftItem> GetDraft(string token, string id, bool full, CancellationToken ct);

    // Both answer the draft with the IDs of its message. A change gives the message another ID.
    Task<EmailDraftItem> CreateDraft(string token, byte[] message, string? threadId, CancellationToken ct);
    Task<EmailDraftItem> UpdateDraft(
        string token,
        string id,
        byte[] message,
        string? threadId,
        CancellationToken ct
    );
    Task<EmailSent> SendDraft(string token, string id, CancellationToken ct);
    Task DeleteDraft(string token, string id, CancellationToken ct);
}
