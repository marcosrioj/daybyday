using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Messages.Dtos.Sms;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    // Capture the typed arguments at the service boundary. Host and Messages tests exercise the real
    // handlers, including their checks on the specific account, message and file.
    private sealed class MessageService : IMessagesService, IMailboxService
    {
        public static readonly Guid Guest = Guid.NewGuid();
        public static readonly Guid Conversation = Guid.NewGuid();
        public static readonly Guid MessageId = Guid.NewGuid();
        public static readonly string Approval = new('a', 32);
        private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

        private static readonly SmsPreviewResultDto TextPreview = new(
            "Ana Sample: Gate 4",
            "+1 *** *** 0120",
            18,
            1,
            "GSM-7",
            "USD",
            17_000,
            Approval,
            null
        );

        private static readonly MessageThreadSummaryDto Summary = new(
            Conversation,
            "sms",
            null,
            "guest",
            "event",
            "event1",
            "Private title",
            false,
            Now,
            null,
            [new("task", "task1", "Private task", null, null)],
            Guest,
            "Sam Guest",
            [],
            "open",
            Now,
            null,
            false,
            1,
            "Private words",
            "received",
            Now,
            Now
        );

        private static EmailSummaryDto MailSummary(string id) =>
            new(
                id,
                "thread1",
                ["INBOX"],
                "Sender <sender@example.test>",
                null,
                "Sample",
                null,
                "",
                true,
                false
            );

        private static EmailMessageDto Full(string id) =>
            new(
                id,
                "thread1",
                null,
                ["INBOX"],
                "Sender <sender@example.test>",
                "user@example.test",
                null,
                null,
                null,
                "Sample",
                null,
                "",
                false,
                false,
                "Synthetic body.",
                [],
                new("gmail", $"{id}@example.test")
            );

        public List<object> Calls { get; } = [];
        public MessageThreadQueryDto? Query { get; private set; }
        public SmsDraftRequestDto? Drafted { get; private set; }
        public EmailSendRequestDto? Sent { get; private set; }
        public int Sends { get; private set; }
        public ApiErrorException? Failure { get; set; }
        public MessageComposeRequestDto? Composed { get; private set; }

        private Task<T> Record<T>(object request, T result)
        {
            if (Failure != null)
            {
                throw Failure;
            }

            Calls.Add(request);
            return Task.FromResult(result);
        }

        public Task<MessageReplayReport> Reprocess(MessageReplayRequestDto request, CancellationToken ct) =>
            Task.FromResult(
                new MessageReplayReport(
                    request.AccountId,
                    request.Channel,
                    "sample",
                    null,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    null,
                    []
                )
            );

        public Task<MessageStatusDto> Status(CancellationToken ct) =>
            Record(
                "status",
                new MessageStatusDto(
                    [],
                    ["sms"],
                    1,
                    0,
                    1,
                    0,
                    180,
                    7,
                    "v1",
                    new(50, 250, 16000, 10, 10485760),
                    null,
                    true
                )
            );

        public Task<MessageThreadPageDto> Threads(MessageThreadQueryDto query, CancellationToken ct)
        {
            Query = query;
            return Record(query, new MessageThreadPageDto([Summary], false, 1));
        }

        public Task<MessageSearchResultDto> Search(MessageSearchRequestDto request, CancellationToken ct)
        {
            Query = new(request.Query);
            return Record(
                request,
                request.Source == "mailbox"
                    ? new MessageSearchResultDto(null, new(Guest, [MailSummary("msg1")], "next", 1))
                    : new MessageSearchResultDto(new([Summary], false, 1), null)
            );
        }

        public Task<MessageThreadReadDto> ReadThread(
            MessageRefDto thread,
            int offset,
            CancellationToken ct
        ) =>
            Record(
                thread,
                thread.RemoteId is { } remote
                    ? new MessageThreadReadDto(null, new(remote, 1, [Full("msg1")], []))
                    : new MessageThreadReadDto(new(Summary, [], false, null, null, Now), null)
            );

        public Task<MessageReadDto> ReadMessage(MessageRefDto message, CancellationToken ct) =>
            Record(message, new MessageReadDto(null, Full(message.RemoteId!)));

        public Task<MessageDraftFindDto> FindDrafts(MessageDraftQueryDto query, CancellationToken ct) =>
            Record(
                query,
                new MessageDraftFindDto(null, new(Guest, [new("r-1", MailSummary("msg3"))], null, 1))
            );

        public Task<MessageDraftReadDto> ReadDraft(MessageRefDto draft, CancellationToken ct) =>
            Record(draft, new MessageDraftReadDto(null, new(draft.RemoteId!, null, Full("msg3"))));

        public Task<MessageDraftResultDto> CreateDraft(MessageDraftRequestDto request, CancellationToken ct)
        {
            Drafted = request.Sms;
            return Record(
                "draft",
                new MessageDraftResultDto(
                    MessageId,
                    Conversation,
                    request.Sms?.ParticipantId,
                    1,
                    request.Sms == null ? null : new("sms", TextPreview, null)
                )
            );
        }

        public Task<MessageDraftResultDto> UpdateDraft(
            MessageRefDto draft,
            MessageDraftUpdateRequestDto request,
            CancellationToken ct
        ) => Record(request, new MessageDraftResultDto(draft.Id ?? MessageId, Conversation, null, 2, null));

        public Task<bool> DeleteDraft(MessageRefDto draft, CancellationToken ct) => Record(draft, true);

        public Task<MessageSendResultDto> SendMessage(MessageComposeRequestDto request, CancellationToken ct)
        {
            Composed = request;
            if (request.Email != null)
            {
                Sends++;
            }

            if (Failure != null)
            {
                throw Failure;
            }

            Sent = request.Email;
            return Record(
                "send",
                new MessageSendResultDto(
                    MessageId,
                    Conversation,
                    request.Email == null ? "pending" : "sent",
                    null,
                    null
                )
            );
        }

        public Task<MessageSendResultDto> Reply(
            MessageRefDto message,
            MessageReplyRequestDto request,
            CancellationToken ct
        )
        {
            if (message.ThreadId != null && request.Approval == null)
            {
                throw new ApiErrorException("message_approval_required", 409)
                {
                    Details = new Dictionary<string, object?>
                    {
                        ["text"] = TextPreview.Text,
                        ["recipient"] = TextPreview.MaskedRecipient,
                        ["approval"] = TextPreview.Approval,
                    },
                };
            }

            return Record(
                request,
                new MessageSendResultDto(
                    MessageId,
                    Conversation,
                    message.ThreadId == null ? "sent" : "pending",
                    null,
                    null
                )
            );
        }

        public Task<MessageSendResultDto> Forward(
            MessageRefDto message,
            MessageForwardRequestDto request,
            CancellationToken ct
        ) => Record(request, new MessageSendResultDto(MessageId, Conversation, "sent", null, null));

        public Task<bool> LinkThread(
            Guid id,
            string itemKind,
            string itemId,
            MessageLinkRequestDto request,
            CancellationToken ct
        ) => Record($"{(request.Linked ? "link" : "unlink")} {itemKind} {itemId} {id:D}", true);

        public Task<EmailFindDto[]> Find(EmailFindRequestDto request, CancellationToken ct) =>
            Record(
                request,
                new EmailFindDto[] { new(Guest, null, [MailSummary("msg1"), MailSummary("msg2")], false) }
            );

        public Task<EmailAttachmentContentDto> Attachment(
            Guid? fileId,
            string? remoteId,
            string? partId,
            Guid? accountId,
            CancellationToken ct
        ) =>
            Record(
                (remoteId, partId),
                new EmailAttachmentContentDto("notes.txt", "text/plain", 4, "text", null)
            );

        public Task<EmailLabelDto[]> Labels(Guid? accountId, CancellationToken ct) =>
            Record("labels", new EmailLabelDto[] { new("INBOX", "INBOX", "system", null, null, null, null) });

        public Task<string> CreateLabel(EmailLabelCreateRequestDto request, CancellationToken ct) =>
            Record(request, "Label_8");

        public Task<bool> UpdateLabel(string id, EmailLabelUpdateRequestDto request, CancellationToken ct) =>
            Record(request, true);

        public Task<bool> DeleteLabel(string id, Guid? accountId, CancellationToken ct) => Record(id, true);

        public Task<bool> Modify(EmailModifyRequestDto request, CancellationToken ct) =>
            Record(request, true);

        public Task<bool> Trash(EmailTrashRequestDto request, CancellationToken ct) => Record(request, true);

        // These operations belong to the signed-in browser.
        public Task<MessageThreadDto> Thread(Guid id, int offset, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> ChangeThread(
            Guid id,
            MessageThreadChangeRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> DeleteThread(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<MessageDto> Message(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<EmailAttachmentContentDto> File(Guid messageId, Guid fileId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<MessageDeliveryDto> Delivery(Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<MessageReviewPageDto> Reviews(int offset, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> ReviewMessage(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> DecideSuggestion(
            Guid messageId,
            MessageSuggestionRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<MessagePreviewResultDto> Preview(
            MessagePreviewRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<MessageDraftPageDto> Drafts(MessageDraftQueryDto query, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<MessageDraftDto> Draft(Guid id, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<MessageSendResultDto> SendDraft(
            MessageRefDto draft,
            MessageSendRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> UpdateParticipant(
            Guid id,
            MessageParticipantUpdateRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> RemoveParticipant(Guid id, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> BlockParticipant(Guid id, MessageBlockRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<MessagePersonDto[]> Blocked(CancellationToken ct) => throw new NotSupportedException();

        public Task<MessageRecordDto> Record(string itemKind, string itemId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> SetReminder(
            string itemKind,
            string itemId,
            MessageReminderRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<MessageNotificationDto[]> Notifications(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> MarkNotificationsRead(
            MessageNotificationsReadRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> Run(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Keep(Guid accountId, MailboxKeepRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> Check(Guid accountId, CancellationToken ct) => throw new NotSupportedException();

        public Task<Guid> StartImport(
            Guid accountId,
            MailboxImportRequestDto request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<bool> CancelImport(Guid accountId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> Clear(Guid accountId, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Change(Guid messageId, MailboxChangeRequestDto request, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
