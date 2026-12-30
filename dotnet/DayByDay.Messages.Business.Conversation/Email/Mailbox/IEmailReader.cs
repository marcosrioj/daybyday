namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// Finds and reads messages. Reading changes nothing in the mailbox.
internal interface IEmailReader : IEmailProvider
{
    Task<EmailIdPage> List(
        string token,
        string? query,
        string[] labels,
        bool spamTrash,
        string? page,
        int limit,
        CancellationToken ct
    );
    Task<EmailItem> Get(string token, string id, CancellationToken ct);

    // Headers, labels and the snippet only.
    Task<EmailItem> Metadata(string token, string id, CancellationToken ct);

    // The same for several messages. One that is gone is left out.
    Task<EmailItem[]> MetadataMany(string token, string[] ids, CancellationToken ct);
    Task<EmailConversation> GetThread(string token, string id, bool full, CancellationToken ct);

    // Attachment IDs may change between reads, so callers read the message first and use its current ID.
    Task<byte[]> Attachment(string token, string message, string attachment, CancellationToken ct);

    // The query of this provider for a filter.
    string Query(EmailFilter filter);

    // Whether the provider itself checked, when the message arrived, that the domain in From sent it.
    bool Verified(EmailItem message);
}
