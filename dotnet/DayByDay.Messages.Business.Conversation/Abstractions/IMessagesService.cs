using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Messages.Business.Conversation.Abstractions;

// The messages of one user on every channel: conversations, people, drafts, sending, and what was done with each message. A
// reference names a message, a conversation or a draft that is saved here, or one that only its mailbox has.
public interface IMessagesService
{
    Task<MessageReplayReport> Reprocess(MessageReplayRequestDto request, CancellationToken ct);

    Task<MessageStatusDto> Status(CancellationToken ct);

    Task<MessageThreadPageDto> Threads(MessageThreadQueryDto query, CancellationToken ct);

    // The newest messages of a conversation. Offset passes over so many of them, to read the earlier ones.
    Task<MessageThreadDto> Thread(Guid id, int offset, CancellationToken ct);
    Task<MessageThreadReadDto> ReadThread(MessageRefDto thread, int offset, CancellationToken ct);
    Task<bool> ChangeThread(Guid id, MessageThreadChangeRequestDto request, CancellationToken ct);
    Task<bool> DeleteThread(Guid id, CancellationToken ct);
    Task<bool> LinkThread(
        Guid id,
        string itemKind,
        string itemId,
        MessageLinkRequestDto request,
        CancellationToken ct
    );

    Task<MessageDto> Message(Guid id, CancellationToken ct);
    Task<MessageReadDto> ReadMessage(MessageRefDto message, CancellationToken ct);
    Task<MessageSearchResultDto> Search(MessageSearchRequestDto request, CancellationToken ct);
    Task<EmailAttachmentContentDto> File(Guid messageId, Guid fileId, CancellationToken ct);
    Task<MessageDeliveryDto> Delivery(Guid messageId, CancellationToken ct);
    Task<MessageReviewPageDto> Reviews(int offset, int limit, CancellationToken ct);
    Task<bool> ReviewMessage(Guid id, CancellationToken ct);
    Task<bool> DecideSuggestion(Guid messageId, MessageSuggestionRequestDto request, CancellationToken ct);

    Task<MessagePreviewResultDto> Preview(MessagePreviewRequestDto request, CancellationToken ct);
    Task<MessageSendResultDto> SendMessage(MessageComposeRequestDto request, CancellationToken ct);
    Task<MessageSendResultDto> Reply(
        MessageRefDto message,
        MessageReplyRequestDto request,
        CancellationToken ct
    );
    Task<MessageSendResultDto> Forward(
        MessageRefDto message,
        MessageForwardRequestDto request,
        CancellationToken ct
    );
    Task<MessageDraftPageDto> Drafts(MessageDraftQueryDto query, CancellationToken ct);
    Task<MessageDraftFindDto> FindDrafts(MessageDraftQueryDto query, CancellationToken ct);
    Task<MessageDraftDto> Draft(Guid id, CancellationToken ct);
    Task<MessageDraftReadDto> ReadDraft(MessageRefDto draft, CancellationToken ct);
    Task<MessageDraftResultDto> CreateDraft(MessageDraftRequestDto request, CancellationToken ct);
    Task<MessageDraftResultDto> UpdateDraft(
        MessageRefDto draft,
        MessageDraftUpdateRequestDto request,
        CancellationToken ct
    );
    Task<bool> DeleteDraft(MessageRefDto draft, CancellationToken ct);
    Task<MessageSendResultDto> SendDraft(
        MessageRefDto draft,
        MessageSendRequestDto request,
        CancellationToken ct
    );

    Task<bool> UpdateParticipant(Guid id, MessageParticipantUpdateRequestDto request, CancellationToken ct);
    Task<bool> RemoveParticipant(Guid id, CancellationToken ct);
    Task<bool> BlockParticipant(Guid id, MessageBlockRequestDto request, CancellationToken ct);
    Task<MessagePersonDto[]> Blocked(CancellationToken ct);

    Task<MessageRecordDto> Record(string itemKind, string itemId, CancellationToken ct);
    Task<bool> SetReminder(
        string itemKind,
        string itemId,
        MessageReminderRequestDto request,
        CancellationToken ct
    );

    Task<MessageNotificationDto[]> Notifications(CancellationToken ct);
    Task<bool> MarkNotificationsRead(MessageNotificationsReadRequestDto request, CancellationToken ct);

    // Does what waits for this user now instead of with the next run of the worker.
    Task<bool> Run(CancellationToken ct);
}
