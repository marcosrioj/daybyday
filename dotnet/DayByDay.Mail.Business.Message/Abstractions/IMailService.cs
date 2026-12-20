using DayByDay.Models.Mail.Dtos.Mail;

namespace DayByDay.Mail.Business.Message.Abstractions;

public interface IMailService
{
    Task<MailStatusDto> Status(CancellationToken ct);
    Task<MailNotificationDto[]> Notifications(CancellationToken ct);
    Task<bool> MarkNotificationsRead(MailNotificationsReadRequestDto request, CancellationToken ct);
    Task<string> SendMessage(MailSendRequestDto request, CancellationToken ct);
    Task<bool> Configure(MailSettingsRequestDto request, CancellationToken ct);
    Task<bool> Watch(CancellationToken ct);
    Task<bool> StopWatch(CancellationToken ct);
    Task<bool> Receive(MailPushRequestDto request, string? authorization, CancellationToken ct);

    // Read the mailbox. These need the original Gmail read permission.
    Task<MailSearchPageDto> Search(MailSearchRequestDto request, CancellationToken ct);
    Task<MailMessageDto> GetMessage(string id, CancellationToken ct);
    Task<MailThreadDto> GetThread(string id, CancellationToken ct);
    Task<MailAttachmentContentDto> GetAttachment(string messageId, string partId, CancellationToken ct);
    Task<MailLabelDto[]> Labels(CancellationToken ct);
    Task<MailDraftPageDto> Drafts(MailDraftSearchRequestDto request, CancellationToken ct);
    Task<MailDraftDto> GetDraft(string id, CancellationToken ct);

    // Send in a conversation or pass a message on. These need the original send permission.
    Task<string> Reply(MailReplyRequestDto request, CancellationToken ct);
    Task<string> Forward(MailForwardRequestDto request, CancellationToken ct);

    // Drafts, labels and mailbox changes need the Gmail management permission.
    Task<string> SendDraft(MailDraftActionRequestDto request, CancellationToken ct);
    Task<string> CreateDraft(MailDraftCreateRequestDto request, CancellationToken ct);
    Task<bool> UpdateDraft(string id, MailDraftUpdateRequestDto request, CancellationToken ct);
    Task<bool> DeleteDraft(MailDraftActionRequestDto request, CancellationToken ct);
    Task<string> CreateLabel(MailLabelCreateRequestDto request, CancellationToken ct);
    Task<bool> UpdateLabel(string id, MailLabelUpdateRequestDto request, CancellationToken ct);
    Task<bool> DeleteLabel(string id, CancellationToken ct);
    Task<bool> Modify(MailModifyRequestDto request, CancellationToken ct);
    Task<bool> Trash(MailTrashRequestDto request, CancellationToken ct);
}
