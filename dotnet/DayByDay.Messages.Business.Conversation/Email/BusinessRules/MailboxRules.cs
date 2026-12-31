using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;

namespace DayByDay.Messages.Business.Conversation.Email.BusinessRules;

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
        EmailRules.Upload[] Attachments
    );

    public static Search Validate(EmailSearchRequestDto request) =>
        new(
            Query(request.Query),
            Labels("labelIds", request.LabelIds),
            request.IncludeSpamTrash,
            Page(request.PageToken),
            Limit(request.Limit)
        );

    public static Search Validate(EmailDraftSearchRequestDto request) =>
        new(Query(request.Query), [], false, Page(request.PageToken), Limit(request.Limit));

    // An ID that the mailbox gave to a message, a conversation, a draft or a part of a message.
    public static string RemoteId(string? id) => RemoteId("remoteId", id);

    private static string RemoteId(string field, string? id) =>
        EmailIds.Valid(id)
            ? id!
            : throw EmailRules.Invalid(field, "Use a remoteId that messages_search returned.");

    public static string ThreadId(string? id) =>
        EmailIds.Valid(id)
            ? id!
            : throw EmailRules.Invalid(
                "remoteThreadId",
                "Use a remoteThreadId that messages_search returned."
            );

    public static string DraftId(string? id) =>
        EmailIds.Valid(id)
            ? id!
            : throw EmailRules.Invalid(
                "remoteDraftId",
                "Use a remoteDraftId that messages_drafts_list returned."
            );

    public static string Part(string? id) =>
        id != null && PartId().IsMatch(id)
            ? id
            : throw EmailRules.Invalid("partId", "Use the partId of a file that messages_get returned.");

    // Only labels the user made can be renamed or deleted.
    public static string UserLabelId(IEmailLabels provider, string? id) =>
        EmailIds.Valid(id) && provider.IsUserLabel(id!)
            ? id!
            : throw InvalidLabel(
                "labelId",
                "Use the ID of a label the user made, from messages_labels_list. A system label cannot change."
            );

    public static Composed Validate(MessageForwardRequestDto request)
    {
        var to = EmailRules.Addresses("to", request.To);
        var cc = EmailRules.Addresses("cc", request.Cc);
        var bcc = EmailRules.Addresses("bcc", request.Bcc);
        EmailRules.RequireRecipient(to);
        EmailRules.Recipients(to, cc, bcc);
        return new(to, cc, bcc, EmailRules.Body(request.Body), EmailRules.Attachments(request.Attachments));
    }

    // A draft may have no recipients yet. One that answers a message takes the subject of that message.
    public static (Composed Draft, string? Subject) Validate(EmailDraftRequestDto request)
    {
        if (request is { ReplyToId: not null, ReplyToRemoteId: not null })
        {
            throw EmailRules.Invalid("replyToId", "Name the message by replyToId or by replyToRemoteId.");
        }
        if (request.ReplyToRemoteId != null)
        {
            RemoteId("replyToRemoteId", request.ReplyToRemoteId);
        }
        var answers = request.ReplyToId != null || request.ReplyToRemoteId != null;
        if (answers && request.Subject != null)
        {
            throw EmailRules.Invalid(
                "subject",
                "Leave it out. A reply takes the subject of the original message."
            );
        }
        if (!answers && request.ReplyAll)
        {
            throw EmailRules.Invalid("replyAll", "Only a draft that answers a message can reply to all.");
        }
        return (
            Draft(request.To, request.Cc, request.Bcc, request.Body, request.Attachments),
            answers ? null : EmailRules.Subject(request.Subject)
        );
    }

    public static (Composed Draft, string? Subject) Validate(EmailDraftUpdateRequestDto request) =>
        (
            Draft(request.To, request.Cc, request.Bcc, request.Body, request.Attachments),
            request.Subject == null ? null : EmailRules.Subject(request.Subject)
        );

    public static Change Validate(EmailModifyRequestDto request)
    {
        if (
            (request.RemoteIds == null) == (request.RemoteThreadId == null)
            || request.RemoteIds is { Length: 0 or > EmailLimits.MaxModifyMessages }
        )
        {
            throw EmailRules.Invalid(
                "remoteIds",
                $"Send 1 to {EmailLimits.MaxModifyMessages} remoteIds or one remoteThreadId."
            );
        }
        var messages = (request.RemoteIds ?? []).Select(id => RemoteId("remoteIds", id)).ToArray();
        if (messages.Distinct(StringComparer.Ordinal).Count() != messages.Length)
        {
            throw EmailRules.Invalid("remoteIds", "Name each message once.");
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
        Flag(request.Spam, "SPAM", addWhenTrue: true);
        if (
            add.Count + remove.Count == 0
            || add.Count > MaxLabels
            || remove.Count > MaxLabels
            || add.Concat(remove).Distinct(StringComparer.Ordinal).Count() != add.Count + remove.Count
            || add.Concat(remove).Any(label => Reserved.Contains(label))
        )
        {
            throw EmailRules.Invalid(
                "addLabelIds",
                $"Ask for at least one change and name each label once: up to {MaxLabels} added and {MaxLabels} removed, flags included, and none of {string.Join(", ", Reserved)}."
            );
        }
        return new(
            messages,
            request.RemoteThreadId == null ? null : ThreadId(request.RemoteThreadId),
            add.ToArray(),
            remove.ToArray()
        );
    }

    public static void Validate(EmailTrashRequestDto request)
    {
        if ((request.RemoteId == null) == (request.RemoteThreadId == null))
        {
            throw EmailRules.Invalid("remoteId", "Send either remoteId or remoteThreadId.");
        }
        if (request.RemoteId != null)
        {
            RemoteId(request.RemoteId);
        }
        else
        {
            ThreadId(request.RemoteThreadId);
        }
    }

    public static void Validate(EmailLabelCreateRequestDto request)
    {
        LabelName(request.Name);
        LabelStyle(
            request.LabelListVisibility,
            request.MessageListVisibility,
            request.BackgroundColor,
            request.TextColor
        );
    }

    public static void Validate(EmailLabelUpdateRequestDto request)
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
        EmailAttachmentDto[]? attachments
    )
    {
        var toList = EmailRules.Addresses("to", to);
        var ccList = EmailRules.Addresses("cc", cc);
        var bccList = EmailRules.Addresses("bcc", bcc);
        EmailRules.Recipients(toList, ccList, bccList);
        return new(toList, ccList, bccList, EmailRules.Body(body), EmailRules.Attachments(attachments));
    }

    private static string? Query(string? value) =>
        value == null ? null
        : value.Length <= MaxQuery && !value.Any(char.IsControl) ? value.Trim()
        : throw EmailRules.Invalid("query", $"Use at most {MaxQuery} characters on one line.");

    internal static string? Page(string? value) =>
        value == null || PageToken().IsMatch(value)
            ? value
            : throw EmailRules.Invalid("pageToken", "Use the nextPageToken of the previous page.");

    private static int Limit(int value) =>
        value is >= 1 and <= EmailLimits.MaxPage
            ? value
            : throw ApiErrorException.Rejected("invalid_page", "limit", $"Use 1 to {EmailLimits.MaxPage}.");

    private static string[] Labels(string field, string[]? values)
    {
        var labels = values ?? [];
        return labels.Length <= MaxLabels && labels.All(EmailIds.Valid)
            ? labels
            : throw EmailRules.Invalid(
                field,
                $"Use at most {MaxLabels} label IDs from messages_labels_list."
            );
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
        ApiErrorException.Rejected("invalid_email_label", field, reason);
}
