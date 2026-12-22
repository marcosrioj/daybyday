using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;

namespace DayByDay.Mail.Business.Message.BusinessRules;

// Checks for reading and organizing the mailbox. An ID must have a safe shape before it reaches a URL.
internal static partial class MailboxRules
{
    public const int MaxQuery = 500;
    public const int MaxLabels = 20;
    public const int MaxLabelName = 225;

    // The labels for drafts, sent mail and Trash cannot be applied directly. Use the draft and
    // Trash actions instead.
    private static readonly string[] Reserved = ["DRAFT", "SENT", "TRASH", "CHAT"];

    [GeneratedRegex(@"\A#[0-9a-f]{6}\z")]
    private static partial Regex Colour();

    [GeneratedRegex(@"\A[A-Za-z0-9_.~-]{1,512}\z")]
    private static partial Regex PageToken();

    [GeneratedRegex(@"\A[0-9]{1,3}(\.[0-9]{1,3}){0,15}\z")]
    private static partial Regex PartId();

    public sealed record Search(string? Query, string[] Labels, bool SpamTrash, string? Page, int Limit);

    public sealed record Change(string[] Messages, string? Thread, string[] Add, string[] Remove);

    public sealed record Composed(
        string[] To,
        string[] Cc,
        string[] Bcc,
        string Body,
        MailRules.Attachment[] Attachments
    );

    public static Search Validate(MailSearchRequestDto request) =>
        new(
            Query(request.Query),
            Labels("labelIds", request.LabelIds),
            request.IncludeSpamTrash,
            Page(request.PageToken),
            Limit(request.Limit)
        );

    public static Search Validate(MailDraftSearchRequestDto request) =>
        new(Query(request.Query), [], false, Page(request.PageToken), Limit(request.Limit));

    public static string MessageId(string? id) => MessageId("messageId", id);

    private static string MessageId(string field, string? id) =>
        MailIds.Valid(id) ? id! : throw MailRules.Invalid(field, "Use a message ID from mail_search.");

    public static string ThreadId(string? id) =>
        MailIds.Valid(id)
            ? id!
            : throw MailRules.Invalid("threadId", "Use a conversation ID from mail_search.");

    public static string DraftId(string? id) =>
        MailIds.Valid(id) ? id! : throw MailRules.Invalid("draftId", "Use a draft ID from mail_drafts_list.");

    public static string Part(string? id) =>
        id != null && PartId().IsMatch(id)
            ? id
            : throw MailRules.Invalid("partId", "Use the partId of an attachment from mail_get.");

    // Only labels the user made can be renamed or deleted.
    public static string UserLabelId(MailSession mailbox, string? id) =>
        MailIds.Valid(id) && mailbox.Provider.IsUserLabel(id!)
            ? id!
            : throw InvalidLabel(
                "labelId",
                "Use the ID of a label the user made, from mail_labels_list. A system label cannot change."
            );

    public static Composed Validate(MailReplyRequestDto request)
    {
        MessageId(request.MessageId);
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        return new(
            [],
            MailRules.Addresses("cc", request.Cc),
            MailRules.Addresses("bcc", request.Bcc),
            MailRules.Body(request.Body),
            MailRules.Attachments(request.Attachments)
        );
    }

    public static Composed Validate(MailForwardRequestDto request)
    {
        MessageId(request.MessageId);
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        var to = MailRules.Addresses("to", request.To);
        var cc = MailRules.Addresses("cc", request.Cc);
        var bcc = MailRules.Addresses("bcc", request.Bcc);
        MailRules.RequireRecipient(to);
        MailRules.Recipients(to, cc, bcc);
        return new(to, cc, bcc, MailRules.Body(request.Body), MailRules.Attachments(request.Attachments));
    }

    // A draft may have no recipients yet. A reply draft takes its subject from the original message.
    public static (Composed Draft, string? Subject) Validate(MailDraftCreateRequestDto request)
    {
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        if (request.ReplyToMessageId != null)
        {
            MessageId("replyToMessageId", request.ReplyToMessageId);
            if (request.Subject != null)
            {
                throw MailRules.Invalid(
                    "subject",
                    "Leave it out. A reply takes the subject of the original message."
                );
            }
        }
        return (
            Draft(request.To, request.Cc, request.Bcc, request.Body, request.Attachments),
            request.ReplyToMessageId == null ? MailRules.Subject(request.Subject) : null
        );
    }

    public static (Composed Draft, string? Subject) Validate(MailDraftUpdateRequestDto request)
    {
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        return (
            Draft(request.To, request.Cc, request.Bcc, request.Body, request.Attachments),
            request.Subject == null ? null : MailRules.Subject(request.Subject)
        );
    }

    public static void Validate(MailDraftActionRequestDto request)
    {
        DraftId(request.DraftId);
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
    }

    public static Change Validate(MailModifyRequestDto request)
    {
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        if (
            (request.MessageIds == null) == (request.ThreadId == null)
            || request.MessageIds is { Length: 0 or > MailLimits.MaxModifyMessages }
        )
        {
            throw MailRules.Invalid(
                "messageIds",
                $"Send 1 to {MailLimits.MaxModifyMessages} messageIds or one threadId."
            );
        }
        var messages = (request.MessageIds ?? []).Select(id => MessageId("messageIds", id)).ToArray();
        if (messages.Distinct(StringComparer.Ordinal).Count() != messages.Length)
        {
            throw MailRules.Invalid("messageIds", "Name each message once.");
        }
        var add = new List<string>(Labels("addLabelIds", request.AddLabelIds));
        var remove = new List<string>(Labels("removeLabelIds", request.RemoveLabelIds));
        void Flag(bool? value, string label, bool addWhenTrue)
        {
            if (value is { } set)
            {
                (set == addWhenTrue ? add : remove).Add(label);
            }
        }
        Flag(request.Read, "UNREAD", addWhenTrue: false);
        Flag(request.Starred, "STARRED", addWhenTrue: true);
        Flag(request.Archived, "INBOX", addWhenTrue: false);
        Flag(request.Important, "IMPORTANT", addWhenTrue: true);
        if (
            add.Count + remove.Count == 0
            || add.Count > MaxLabels
            || remove.Count > MaxLabels
            || add.Concat(remove).Distinct(StringComparer.Ordinal).Count() != add.Count + remove.Count
            || add.Concat(remove).Any(label => Reserved.Contains(label))
        )
        {
            throw MailRules.Invalid(
                "addLabelIds",
                $"Ask for at least one change and name each label once: up to {MaxLabels} added and {MaxLabels} removed, flags included, and none of {string.Join(", ", Reserved)}."
            );
        }
        return new(
            messages,
            request.ThreadId == null ? null : ThreadId(request.ThreadId),
            add.ToArray(),
            remove.ToArray()
        );
    }

    public static void Validate(MailTrashRequestDto request)
    {
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        if ((request.MessageId == null) == (request.ThreadId == null))
        {
            throw MailRules.Invalid("messageId", "Send either messageId or threadId.");
        }
        if (request.MessageId != null)
        {
            MessageId(request.MessageId);
        }
        else
        {
            ThreadId(request.ThreadId);
        }
    }

    public static void Validate(MailLabelCreateRequestDto request)
    {
        LabelName(request.Name);
        LabelStyle(
            request.LabelListVisibility,
            request.MessageListVisibility,
            request.BackgroundColor,
            request.TextColor
        );
    }

    public static void Validate(MailLabelUpdateRequestDto request)
    {
        if (
            request.Name == null
            && request.LabelListVisibility == null
            && request.MessageListVisibility == null
            && request.BackgroundColor == null
            && request.TextColor == null
        )
        {
            throw InvalidLabel("label", "Send at least one field to change.");
        }
        if (request.Name != null)
        {
            LabelName(request.Name);
        }
        LabelStyle(
            request.LabelListVisibility,
            request.MessageListVisibility,
            request.BackgroundColor,
            request.TextColor
        );
    }

    private static Composed Draft(
        string[]? to,
        string[]? cc,
        string[]? bcc,
        string? body,
        MailAttachmentDto[]? attachments
    )
    {
        var toList = MailRules.Addresses("to", to);
        var ccList = MailRules.Addresses("cc", cc);
        var bccList = MailRules.Addresses("bcc", bcc);
        MailRules.Recipients(toList, ccList, bccList);
        return new(toList, ccList, bccList, MailRules.Body(body), MailRules.Attachments(attachments));
    }

    private static string? Query(string? value) =>
        value == null ? null
        : value.Length <= MaxQuery && !value.Any(char.IsControl) ? value.Trim()
        : throw MailRules.Invalid("query", $"Use at most {MaxQuery} characters on one line.");

    private static string? Page(string? value) =>
        value == null || PageToken().IsMatch(value)
            ? value
            : throw MailRules.Invalid("pageToken", "Use the nextPageToken of the previous page.");

    private static int Limit(int value) =>
        value is >= 1 and <= MailLimits.MaxPage
            ? value
            : throw ApiErrorException.Rejected("invalid_page", "limit", $"Use 1 to {MailLimits.MaxPage}.");

    private static string[] Labels(string field, string[]? values)
    {
        var labels = values ?? [];
        return labels.Length <= MaxLabels && labels.All(MailIds.Valid)
            ? labels
            : throw MailRules.Invalid(field, $"Use at most {MaxLabels} label IDs from mail_labels_list.");
    }

    private static void LabelName(string? name)
    {
        if (
            name is not { Length: > 0 and <= MaxLabelName }
            || name != name.Trim()
            || name.Any(char.IsControl)
            || name.StartsWith('/')
            || name.EndsWith('/')
            || name.Contains("//", StringComparison.Ordinal)
        )
        {
            throw InvalidLabel(
                "name",
                $"Use 1 to {MaxLabelName} characters, without a space or slash at either end."
            );
        }
    }

    private static void LabelStyle(string? list, string? message, string? background, string? text)
    {
        if (list is not (null or "labelShow" or "labelShowIfUnread" or "labelHide"))
        {
            throw InvalidLabel("labelListVisibility", "Use labelShow, labelShowIfUnread or labelHide.");
        }
        if (message is not (null or "show" or "hide"))
        {
            throw InvalidLabel("messageListVisibility", "Use show or hide.");
        }
        if (
            (background == null) != (text == null)
            || background != null && (!Colour().IsMatch(background) || !Colour().IsMatch(text!))
        )
        {
            throw InvalidLabel(
                "backgroundColor",
                "Send backgroundColor and textColor together, each as #rrggbb from the provider's palette."
            );
        }
    }

    private static ApiErrorException InvalidLabel(string field, string reason) =>
        ApiErrorException.Rejected("invalid_mail_label", field, reason);
}
