using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Messages.Business.Conversation.Email.Abstractions;

// The mailboxes themselves: what of them is saved here, and changes in them. A null account means the only one that is
// connected.
public interface IMailboxService
{
    Task<bool> Keep(Guid accountId, MailboxKeepRequestDto request, CancellationToken ct);
    Task<bool> Check(Guid accountId, CancellationToken ct);
    Task<Guid> StartImport(Guid accountId, MailboxImportRequestDto request, CancellationToken ct);
    Task<bool> CancelImport(Guid accountId, CancellationToken ct);

    // Deletes the copies that are saved here. The mailbox keeps its mail.
    Task<bool> Clear(Guid accountId, CancellationToken ct);

    // Changes one saved message in its mailbox, such as its star. How it is read here is something else.
    Task<bool> Change(Guid messageId, MailboxChangeRequestDto request, CancellationToken ct);

    // The live mailbox. Only an assistant with an email permission gets here.
    Task<EmailFindDto[]> Find(EmailFindRequestDto request, CancellationToken ct);
    Task<EmailAttachmentContentDto> Attachment(
        Guid? fileId,
        string? remoteId,
        string? partId,
        Guid? accountId,
        CancellationToken ct
    );
    Task<EmailLabelDto[]> Labels(Guid? accountId, CancellationToken ct);
    Task<string> CreateLabel(EmailLabelCreateRequestDto request, CancellationToken ct);
    Task<bool> UpdateLabel(string id, EmailLabelUpdateRequestDto request, CancellationToken ct);
    Task<bool> DeleteLabel(string id, Guid? accountId, CancellationToken ct);
    Task<bool> Modify(EmailModifyRequestDto request, CancellationToken ct);
    Task<bool> Trash(EmailTrashRequestDto request, CancellationToken ct);
}
