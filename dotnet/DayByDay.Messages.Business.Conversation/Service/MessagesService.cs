using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Business.Conversation.Commands.BlockParticipant;
using DayByDay.Messages.Business.Conversation.Commands.ChangeThread;
using DayByDay.Messages.Business.Conversation.Commands.CreateDraft;
using DayByDay.Messages.Business.Conversation.Commands.DecideSuggestion;
using DayByDay.Messages.Business.Conversation.Commands.DeleteDraft;
using DayByDay.Messages.Business.Conversation.Commands.DeleteThread;
using DayByDay.Messages.Business.Conversation.Commands.ForwardMessage;
using DayByDay.Messages.Business.Conversation.Commands.LinkThread;
using DayByDay.Messages.Business.Conversation.Commands.MarkNotificationsRead;
using DayByDay.Messages.Business.Conversation.Commands.RemoveParticipant;
using DayByDay.Messages.Business.Conversation.Commands.ReplyMessage;
using DayByDay.Messages.Business.Conversation.Commands.ReprocessMessages;
using DayByDay.Messages.Business.Conversation.Commands.ReviewMessage;
using DayByDay.Messages.Business.Conversation.Commands.RunMessages;
using DayByDay.Messages.Business.Conversation.Commands.SendDraft;
using DayByDay.Messages.Business.Conversation.Commands.SendMessage;
using DayByDay.Messages.Business.Conversation.Commands.SetReminder;
using DayByDay.Messages.Business.Conversation.Commands.UpdateDraft;
using DayByDay.Messages.Business.Conversation.Commands.UpdateParticipant;
using DayByDay.Messages.Business.Conversation.Queries.FindDrafts;
using DayByDay.Messages.Business.Conversation.Queries.GetDelivery;
using DayByDay.Messages.Business.Conversation.Queries.GetDraft;
using DayByDay.Messages.Business.Conversation.Queries.GetMessage;
using DayByDay.Messages.Business.Conversation.Queries.GetMessageFile;
using DayByDay.Messages.Business.Conversation.Queries.GetMessageStatus;
using DayByDay.Messages.Business.Conversation.Queries.GetPreview;
using DayByDay.Messages.Business.Conversation.Queries.GetRecordMessages;
using DayByDay.Messages.Business.Conversation.Queries.GetThread;
using DayByDay.Messages.Business.Conversation.Queries.ListBlocked;
using DayByDay.Messages.Business.Conversation.Queries.ListDrafts;
using DayByDay.Messages.Business.Conversation.Queries.ListNotifications;
using DayByDay.Messages.Business.Conversation.Queries.ListReviews;
using DayByDay.Messages.Business.Conversation.Queries.ListThreads;
using DayByDay.Messages.Business.Conversation.Queries.ReadDraft;
using DayByDay.Messages.Business.Conversation.Queries.ReadMessage;
using DayByDay.Messages.Business.Conversation.Queries.ReadThread;
using DayByDay.Messages.Business.Conversation.Queries.SearchMessages;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Service;

public sealed class MessagesService(ISender sender) : IMessagesService
{
    public async Task<MessageReplayReport> Reprocess(MessageReplayRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.Reprocess");
        return await sender.Send(new ReprocessMessagesCommand(request), ct);
    }

    public async Task<MessageStatusDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Status");
        return await sender.Send(new GetMessageStatusQuery(), ct);
    }

    public async Task<MessageThreadPageDto> Threads(MessageThreadQueryDto query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        using var activity = FeatureTelemetry.Start("Messages.Threads");
        return await sender.Send(new ListThreadsQuery(query), ct);
    }

    public async Task<MessageThreadDto> Thread(Guid id, int offset, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Thread");
        return await sender.Send(new GetThreadQuery(id, offset), ct);
    }

    public async Task<MessageThreadReadDto> ReadThread(MessageRefDto thread, int offset, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(thread);
        using var activity = FeatureTelemetry.Start("Messages.ReadThread");
        return await sender.Send(new ReadThreadQuery(thread, offset), ct);
    }

    public async Task<bool> ChangeThread(Guid id, MessageThreadChangeRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.ChangeThread");
        return await sender.Send(new ChangeThreadCommand(id, request), ct);
    }

    public async Task<bool> DeleteThread(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.DeleteThread");
        return await sender.Send(new DeleteThreadCommand(id), ct);
    }

    public async Task<bool> LinkThread(
        Guid id,
        string itemKind,
        string itemId,
        MessageLinkRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.LinkThread");
        return await sender.Send(new LinkThreadCommand(id, itemKind, itemId, request.Linked), ct);
    }

    public async Task<MessageDto> Message(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Message");
        return await sender.Send(new GetMessageQuery(id), ct);
    }

    public async Task<MessageReadDto> ReadMessage(MessageRefDto message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var activity = FeatureTelemetry.Start("Messages.ReadMessage");
        return await sender.Send(new ReadMessageQuery(message), ct);
    }

    public async Task<MessageSearchResultDto> Search(MessageSearchRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.Search");
        return await sender.Send(new SearchMessagesQuery(request), ct);
    }

    public async Task<EmailAttachmentContentDto> File(Guid messageId, Guid fileId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.File");
        return await sender.Send(new GetMessageFileQuery(messageId, fileId), ct);
    }

    public async Task<MessageDeliveryDto> Delivery(Guid messageId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Delivery");
        return await sender.Send(new GetDeliveryQuery(messageId), ct);
    }

    public async Task<MessageReviewPageDto> Reviews(int offset, int limit, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Reviews");
        return await sender.Send(new ListReviewsQuery(offset, limit), ct);
    }

    public async Task<bool> ReviewMessage(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.ReviewMessage");
        return await sender.Send(new ReviewMessageCommand(id), ct);
    }

    public async Task<bool> DecideSuggestion(
        Guid messageId,
        MessageSuggestionRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.DecideSuggestion");
        return await sender.Send(new DecideSuggestionCommand(messageId, request.Apply, request.Version), ct);
    }

    public async Task<MessagePreviewResultDto> Preview(MessagePreviewRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.Preview");
        return await sender.Send(new GetPreviewQuery(request), ct);
    }

    public async Task<MessageSendResultDto> SendMessage(
        MessageComposeRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.Send");
        return await sender.Send(new SendMessageCommand(request), ct);
    }

    public async Task<MessageSendResultDto> Reply(
        MessageRefDto message,
        MessageReplyRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.Reply");
        return await sender.Send(new ReplyMessageCommand(message, request), ct);
    }

    public async Task<MessageSendResultDto> Forward(
        MessageRefDto message,
        MessageForwardRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.Forward");
        return await sender.Send(new ForwardMessageCommand(message, request), ct);
    }

    public async Task<MessageDraftPageDto> Drafts(MessageDraftQueryDto query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        using var activity = FeatureTelemetry.Start("Messages.Drafts");
        return await sender.Send(new ListDraftsQuery(query), ct);
    }

    public async Task<MessageDraftFindDto> FindDrafts(MessageDraftQueryDto query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        using var activity = FeatureTelemetry.Start("Messages.FindDrafts");
        return await sender.Send(new FindDraftsQuery(query), ct);
    }

    public async Task<MessageDraftDto> Draft(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Draft");
        return await sender.Send(new GetDraftQuery(id), ct);
    }

    public async Task<MessageDraftReadDto> ReadDraft(MessageRefDto draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        using var activity = FeatureTelemetry.Start("Messages.ReadDraft");
        return await sender.Send(new ReadDraftQuery(draft), ct);
    }

    public async Task<MessageDraftResultDto> CreateDraft(MessageDraftRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.CreateDraft");
        return await sender.Send(new CreateDraftCommand(request), ct);
    }

    public async Task<MessageDraftResultDto> UpdateDraft(
        MessageRefDto draft,
        MessageDraftUpdateRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.UpdateDraft");
        return await sender.Send(new UpdateDraftCommand(draft, request), ct);
    }

    public async Task<bool> DeleteDraft(MessageRefDto draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        using var activity = FeatureTelemetry.Start("Messages.DeleteDraft");
        return await sender.Send(new DeleteDraftCommand(draft), ct);
    }

    public async Task<MessageSendResultDto> SendDraft(
        MessageRefDto draft,
        MessageSendRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.SendDraft");
        return await sender.Send(new SendDraftCommand(draft, request), ct);
    }

    public async Task<bool> UpdateParticipant(
        Guid id,
        MessageParticipantUpdateRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.UpdateParticipant");
        return await sender.Send(new UpdateParticipantCommand(id, request), ct);
    }

    public async Task<bool> RemoveParticipant(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.RemoveParticipant");
        return await sender.Send(new RemoveParticipantCommand(id), ct);
    }

    public async Task<bool> BlockParticipant(Guid id, MessageBlockRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.BlockParticipant");
        return await sender.Send(new BlockParticipantCommand(id, request.Blocked), ct);
    }

    public async Task<MessagePersonDto[]> Blocked(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Blocked");
        return await sender.Send(new ListBlockedQuery(), ct);
    }

    public async Task<MessageRecordDto> Record(string itemKind, string itemId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Record");
        return await sender.Send(new GetRecordMessagesQuery(itemKind, itemId), ct);
    }

    public async Task<bool> SetReminder(
        string itemKind,
        string itemId,
        MessageReminderRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.SetReminder");
        return await sender.Send(new SetReminderCommand(itemKind, itemId, request), ct);
    }

    public async Task<MessageNotificationDto[]> Notifications(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Notifications");
        return await sender.Send(new ListNotificationsQuery(), ct);
    }

    public async Task<bool> MarkNotificationsRead(
        MessageNotificationsReadRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Messages.MarkNotificationsRead");
        return await sender.Send(new MarkNotificationsReadCommand(request.Ids), ct);
    }

    public async Task<bool> Run(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Messages.Run");
        return await sender.Send(new RunMessagesCommand(), ct);
    }
}
