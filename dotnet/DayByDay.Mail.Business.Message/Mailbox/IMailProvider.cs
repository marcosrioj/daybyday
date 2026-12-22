namespace DayByDay.Mail.Business.Message.Mailbox;

// A mail service, such as Gmail. Everything DayByDay does with mail goes through this interface, so supporting another
// provider means registering another implementation. Nothing here is stored: the mailbox stays at the provider.
//
// System labels have the same IDs at every provider: INBOX, UNREAD, STARRED, IMPORTANT, SENT, DRAFT, SPAM and TRASH. A
// search query is in the provider's own syntax. A position in the mailbox is text that only its provider understands.
// Every call takes an access token. A failure is one of the mail_* codes, or provider_reconnect.
internal interface IMailProvider
{
    // The same ID as the account provider that connects the mailbox.
    string Id { get; }

    // How a task or an event names this mailbox as the place it came from. The account above also holds the calendar.
    string Source { get; }

    // Whether the installation is set up to be told about new mail.
    bool CanWatch { get; }

    // The conversation in the provider's own web page.
    string WebLink(string email, string threadId);

    // Whether the user made this label, so it can be renamed and deleted.
    bool IsUserLabel(string id);

    Task<MailIdPage> List(
        string token,
        string? query,
        string[] labels,
        bool spamTrash,
        string? page,
        int limit,
        CancellationToken ct
    );
    Task<MailItem> Get(string token, string id, CancellationToken ct);

    // Headers, labels and the snippet only.
    Task<MailItem> Metadata(string token, string id, CancellationToken ct);

    // The same for several messages. One that is gone is left out.
    Task<MailItem[]> MetadataMany(string token, string[] ids, CancellationToken ct);
    Task<MailConversation> GetThread(string token, string id, bool full, CancellationToken ct);

    // Attachment IDs may change between reads, so callers read the message first and use its current ID.
    Task<byte[]> Attachment(string token, string message, string attachment, CancellationToken ct);

    // Sends the RFC 822 bytes once, in the conversation when one is named. A lost answer is mail_send_unconfirmed and is
    // never sent again.
    Task<MailSent> Send(string token, byte[] message, CancellationToken ct, string? threadId = null);

    Task<MailIdPage> Drafts(string token, string? query, string? page, int limit, CancellationToken ct);
    Task<MailDraftItem> GetDraft(string token, string id, bool full, CancellationToken ct);
    Task<string> CreateDraft(string token, byte[] message, string? threadId, CancellationToken ct);
    Task UpdateDraft(string token, string id, byte[] message, string? threadId, CancellationToken ct);
    Task<MailSent> SendDraft(string token, string id, CancellationToken ct);
    Task DeleteDraft(string token, string id, CancellationToken ct);

    Task<MailLabel[]> Labels(string token, CancellationToken ct);
    Task<MailLabel> GetLabel(string token, string id, CancellationToken ct);
    Task<MailLabel> CreateLabel(string token, MailLabelEdit label, CancellationToken ct);
    Task<MailLabel> PatchLabel(string token, string id, MailLabelEdit label, CancellationToken ct);
    Task DeleteLabel(string token, string id, CancellationToken ct);

    Task Modify(string token, string[] messages, string[] add, string[] remove, CancellationToken ct);
    Task ModifyThread(string token, string id, string[] add, string[] remove, CancellationToken ct);
    Task Trash(string token, bool thread, string id, bool trashed, CancellationToken ct);

    // Asks the provider to report new inbox mail until ExpiresUtc. Position is where the mailbox is now.
    Task<MailWatch> StartWatch(string token, CancellationToken ct);
    Task StopWatch(string token, CancellationToken ct);
    Task<string> Latest(string token, CancellationToken ct);

    // Whether the position already covers what a notification reported.
    bool Covers(string position, string reported);

    // New inbox messages after a position, at most limit. Null when the provider no longer knows the position.
    Task<MailChanges?> Changes(string token, string position, int limit, CancellationToken ct);
}
