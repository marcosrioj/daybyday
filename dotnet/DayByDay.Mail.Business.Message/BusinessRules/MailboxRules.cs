using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;

namespace DayByDay.Mail.Business.Message.BusinessRules;

// Checks for reading and organizing the mailbox. IDs must look like Gmail's before they reach a URL.
internal static partial class MailboxRules
{
    public const int MaxQuery = 500;
    public const int MaxLabels = 20;
    public const int MaxLabelName = 225;

    // Gmail's labels for drafts, sent mail and Trash cannot be applied directly. Use the draft and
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
            Labels(request.LabelIds),
            request.IncludeSpamTrash,
            Page(request.PageToken),
            Limit(request.Limit)
        );

    public static Search Validate(MailDraftSearchRequestDto request) =>
        new(Query(request.Query), [], false, Page(request.PageToken), Limit(request.Limit));

    public static string MessageId(string? id) => GoogleMail.ValidId(id) ? id! : throw MailRules.Invalid();

    public static string ThreadId(string? id) => GoogleMail.ValidId(id) ? id! : throw MailRules.Invalid();

    public static string DraftId(string? id) => GoogleMail.ValidDraftId(id) ? id! : throw MailRules.Invalid();

    public static string Part(string? id) =>
        id != null && PartId().IsMatch(id) ? id : throw MailRules.Invalid();

    // Only labels the owner created can be renamed or deleted. Their IDs start with Label_.
    public static string UserLabelId(string? id) =>
        GoogleMail.ValidLabelId(id) && id!.StartsWith("Label_", StringComparison.Ordinal)
            ? id
            : throw InvalidLabel();

    public static Composed Validate(MailReplyRequestDto request)
    {
        MessageId(request.MessageId);
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        if (!MailRules.ValidBody(request.Body))
        {
            throw MailRules.Invalid();
        }
        return new(
            [],
            MailRules.Addresses(request.Cc ?? []),
            MailRules.Addresses(request.Bcc ?? []),
            request.Body,
            MailRules.Attachments(request.Attachments)
        );
    }

    public static Composed Validate(MailForwardRequestDto request)
    {
        MessageId(request.MessageId);
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        var to = MailRules.Addresses(request.To);
        var cc = MailRules.Addresses(request.Cc ?? []);
        var bcc = MailRules.Addresses(request.Bcc ?? []);
        if (to.Length == 0 || !MailRules.Distinct(to, cc, bcc) || !MailRules.ValidBody(request.Body))
        {
            throw MailRules.Invalid();
        }
        return new(to, cc, bcc, request.Body, MailRules.Attachments(request.Attachments));
    }

    // A draft may have no recipients yet. A reply draft takes its subject from the original message.
    public static (Composed Draft, string? Subject) Validate(MailDraftCreateRequestDto request)
    {
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        if (request.ReplyToMessageId != null)
        {
            MessageId(request.ReplyToMessageId);
            if (request.Subject != null)
            {
                throw MailRules.Invalid();
            }
        }
        return (
            Draft(request.To, request.Cc, request.Bcc, request.Body, request.Attachments),
            request.ReplyToMessageId == null ? Subject(request.Subject) : null
        );
    }

    public static (Composed Draft, string? Subject) Validate(MailDraftUpdateRequestDto request)
    {
        MailRules.Link(request.ListId, request.TaskId, request.EventId);
        return (
            Draft(request.To, request.Cc, request.Bcc, request.Body, request.Attachments),
            request.Subject == null ? null : Subject(request.Subject)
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
            throw MailRules.Invalid();
        }
        var messages = (request.MessageIds ?? []).Select(MessageId).ToArray();
        if (messages.Distinct(StringComparer.Ordinal).Count() != messages.Length)
        {
            throw MailRules.Invalid();
        }
        var add = new List<string>(Labels(request.AddLabelIds));
        var remove = new List<string>(Labels(request.RemoveLabelIds));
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
            throw MailRules.Invalid();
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
            throw MailRules.Invalid();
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
            throw InvalidLabel();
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
        var toList = MailRules.Addresses(to ?? []);
        var ccList = MailRules.Addresses(cc ?? []);
        var bccList = MailRules.Addresses(bcc ?? []);
        if (!MailRules.Distinct(toList, ccList, bccList) || !MailRules.ValidBody(body))
        {
            throw MailRules.Invalid();
        }
        return new(toList, ccList, bccList, body!, MailRules.Attachments(attachments));
    }

    private static string Subject(string? value)
    {
        var subject = value?.Trim() ?? "";
        return subject.Length is 0 or > MailRules.MaxSubject || subject.Any(char.IsControl)
            ? throw MailRules.Invalid()
            : subject;
    }

    private static string? Query(string? value) =>
        value == null ? null
        : value.Length <= MaxQuery && !value.Any(char.IsControl) ? value.Trim()
        : throw MailRules.Invalid();

    private static string? Page(string? value) =>
        value == null || PageToken().IsMatch(value) ? value : throw MailRules.Invalid();

    private static int Limit(int value) =>
        value is >= 1 and <= MailLimits.MaxPage ? value : throw new ApiErrorException("invalid_page");

    private static string[] Labels(string[]? values)
    {
        var labels = values ?? [];
        return labels.Length <= MaxLabels && labels.All(GoogleMail.ValidLabelId)
            ? labels
            : throw MailRules.Invalid();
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
            throw InvalidLabel();
        }
    }

    private static void LabelStyle(string? list, string? message, string? background, string? text)
    {
        if (
            list is not (null or "labelShow" or "labelShowIfUnread" or "labelHide")
            || message is not (null or "show" or "hide")
            || (background == null) != (text == null)
            || background != null && (!Colour().IsMatch(background) || !Colour().IsMatch(text!))
        )
        {
            throw InvalidLabel();
        }
    }

    private static ApiErrorException InvalidLabel() => new("invalid_mail_label");
}
