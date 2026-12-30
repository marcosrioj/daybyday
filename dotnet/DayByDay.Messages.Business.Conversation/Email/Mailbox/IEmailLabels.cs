namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// Manages the labels of the mailbox.
internal interface IEmailLabels : IEmailProvider
{
    // Whether the user made this label, so it can be renamed and deleted.
    bool IsUserLabel(string id);

    Task<EmailLabel[]> Labels(string token, CancellationToken ct);
    Task<EmailLabel> GetLabel(string token, string id, CancellationToken ct);
    Task<EmailLabel> CreateLabel(string token, EmailLabelEdit label, CancellationToken ct);
    Task<EmailLabel> PatchLabel(string token, string id, EmailLabelEdit label, CancellationToken ct);
    Task DeleteLabel(string token, string id, CancellationToken ct);
}
