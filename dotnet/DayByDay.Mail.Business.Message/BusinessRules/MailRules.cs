using System.Collections.Frozen;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Security.Business.Session.Activity;
using Microsoft.AspNetCore.StaticFiles;

namespace DayByDay.Mail.Business.Message.BusinessRules;

internal static partial class MailRules
{
    public const int MaxRecipients = 50;
    public const int MaxSubject = 250;
    public const int MaxBody = 16_000;
    public const int MaxFileName = 200;
    private const string Binary = "application/octet-stream";

    // Mail providers refuse these types, Gmail among them. See https://support.google.com/mail/answer/6590.
    private static readonly FrozenSet<string> Blocked = new[]
    {
        ".ade",
        ".adp",
        ".apk",
        ".appx",
        ".appxbundle",
        ".bat",
        ".cab",
        ".chm",
        ".cmd",
        ".com",
        ".cpl",
        ".diagcab",
        ".diagcfg",
        ".diagpkg",
        ".dll",
        ".dmg",
        ".ex",
        ".ex_",
        ".exe",
        ".hta",
        ".img",
        ".ins",
        ".iso",
        ".isp",
        ".jar",
        ".jnlp",
        ".js",
        ".jse",
        ".lib",
        ".lnk",
        ".mde",
        ".mjs",
        ".msc",
        ".msi",
        ".msix",
        ".msixbundle",
        ".msp",
        ".mst",
        ".nsh",
        ".pif",
        ".ps1",
        ".scr",
        ".sct",
        ".shb",
        ".sys",
        ".vb",
        ".vbe",
        ".vbs",
        ".vhd",
        ".vxd",
        ".wsc",
        ".wsf",
        ".wsh",
        ".xll",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FileExtensionContentTypeProvider Types = new();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9!#$&^_.+-]{0,62}/[a-z0-9][a-z0-9!#$&^_.+-]{0,126}\z")]
    private static partial Regex MediaType();

    public sealed record Message(
        string[] To,
        string[] Cc,
        string[] Bcc,
        string Subject,
        string Body,
        Upload[] Attachments
    );

    // Text marks content supplied as UTF-8 text, which is labelled with its charset.
    public sealed record Attachment(string FileName, string ContentType, byte[] Data, bool Text);

    // A file of a DayByDay record, or of a message by its part. MailFiles reads it. FileName and ContentType replace its own.
    public sealed record SavedFile(
        string? AttachmentId,
        string? MessageId,
        string? PartId,
        string? FileName,
        string? ContentType
    );

    // A checked file of a request: the file itself, or where it is saved. Exactly one is set.
    public sealed record Upload(Attachment? File, SavedFile? Saved);

    public static Message Validate(MailSendRequestDto request)
    {
        var to = Addresses("to", request.To);
        var cc = Addresses("cc", request.Cc);
        var bcc = Addresses("bcc", request.Bcc);
        RequireRecipient(to);
        Recipients(to, cc, bcc);
        var subject = Subject(request.Subject);
        var body = Body(request.Body);
        Link(request.ListId, request.TaskId, request.EventId);
        return new Message(to, cc, bcc, subject, body, Attachments(request.Attachments));
    }

    internal static void RequireRecipient(string[] to)
    {
        if (to.Length == 0)
        {
            throw Invalid("to", "Name at least one recipient.");
        }
    }

    // At most 50 recipients in total and none repeated across To, Cc and Bcc.
    internal static void Recipients(params string[][] groups)
    {
        var all = groups.SelectMany(group => group).ToArray();
        if (
            all.Length > MaxRecipients
            || all.Distinct(StringComparer.OrdinalIgnoreCase).Count() != all.Length
        )
        {
            throw Invalid("to", $"Use at most {MaxRecipients} addresses in to, cc and bcc, each one once.");
        }
    }

    internal static string Subject(string? value)
    {
        var subject = value?.Trim() ?? "";
        return subject.Length is 0 or > MaxSubject || subject.Any(char.IsControl)
            ? throw Invalid("subject", $"Use 1 to {MaxSubject} characters on one line.")
            : subject;
    }

    internal static string Body(string? body) =>
        body is { Length: <= MaxBody } && !body.Contains('\0')
            ? body
            : throw Invalid("body", $"Send plain text of at most {MaxBody} characters.");

    // Either listId with taskId, or eventId, or neither.
    internal static void Link(string? listId, string? taskId, string? eventId)
    {
        var task = listId != null || taskId != null;
        if (
            task && (string.IsNullOrEmpty(listId) || string.IsNullOrEmpty(taskId))
            || task && eventId != null
            || eventId is { Length: 0 }
        )
        {
            throw Invalid("taskId", "Send taskId with its listId, or eventId alone.");
        }
    }

    // Checks each file and the highest limits. MailFiles applies the limits that the admin set.
    internal static Upload[] Attachments(MailAttachmentDto[]? values)
    {
        if (values == null)
        {
            return [];
        }
        if (values.Length > MailLimits.MaxAttachments)
        {
            throw TooLarge(MailLimits.MaxAttachments, MailLimits.MaxAttachmentBytes);
        }
        var result = new List<Upload>();
        long total = 0;
        foreach (var value in values)
        {
            var saved = value?.AttachmentId != null || value?.MessageId != null || value?.PartId != null;
            var name = value?.FileName?.Trim();
            // Quotes, slashes and control characters could escape a MIME parameter or imply a path.
            // A trailing dot would hide the real extension from the check below.
            if (
                value == null
                || (name == null ? !saved : !ValidName(name))
                || Sources(value) != 1
                || (value.MessageId == null) != (value.PartId == null)
            )
            {
                throw InvalidAttachment(
                    $"Each file needs a name of 1 to {MaxFileName} characters without quotes or slashes, and either text or base64. A saved file needs attachmentId, or messageId with partId, instead and may leave out the name."
                );
            }
            if (name != null)
            {
                RequireAllowed(name);
            }
            var given = value.ContentType?.Trim().ToLowerInvariant();
            if (given != null && !MediaType().IsMatch(given))
            {
                throw InvalidAttachment("contentType must be a media type, such as text/csv.");
            }
            if (saved)
            {
                if (value.MessageId != null)
                {
                    MailboxRules.MessageId(value.MessageId);
                    MailboxRules.Part(value.PartId);
                }
                result.Add(new(null, new(value.AttachmentId, value.MessageId, value.PartId, name, given)));
                continue;
            }
            if (value.Text?.Contains('\0') == true)
            {
                throw InvalidAttachment("Send a file that is not text as base64.");
            }
            // Estimate first so that an oversized file is never decoded. Padding makes base64 at most two bytes shorter.
            var estimate =
                value.Text != null
                    ? Encoding.UTF8.GetByteCount(value.Text)
                    : value.Base64!.Count(c => !char.IsWhiteSpace(c)) / 4L * 3 - 2;
            if (total + estimate > MailLimits.MaxAttachmentBytes)
            {
                throw TooLarge(MailLimits.MaxAttachments, MailLimits.MaxAttachmentBytes);
            }
            var data = value.Text != null ? Encoding.UTF8.GetBytes(value.Text) : Decode(value.Base64!);
            total += data.Length;
            if (total > MailLimits.MaxAttachmentBytes)
            {
                throw TooLarge(MailLimits.MaxAttachments, MailLimits.MaxAttachmentBytes);
            }
            var type = given ?? TypeOf(name!) ?? (value.Text != null ? "text/plain" : Binary);
            result.Add(new(new Attachment(name!, type, data, value.Text != null), null));
        }
        return result.ToArray();
    }

    private static bool ValidName(string name) =>
        name.Length is > 0 and <= MaxFileName
        && !name.Any(c => char.IsControl(c) || c is '/' or '\\' or '"')
        && !name.EndsWith('.');

    // How many places a file names for its content.
    private static int Sources(MailAttachmentDto value) =>
        new[] { value.Text, value.Base64, value.AttachmentId, value.MessageId ?? value.PartId }.Count(
            source => source != null
        );

    internal static void RequireAllowed(string name)
    {
        if (Blocked.Contains(Path.GetExtension(name)))
        {
            throw new ApiErrorException("blocked_mail_attachment")
            {
                Details = new Dictionary<string, object?> { ["field"] = "attachments" },
            };
        }
    }

    // The type of a file saved in DayByDay. One that says nothing useful gives way to the type of the extension.
    internal static string StoredType(string name, string? saved)
    {
        var type = saved?.ToLowerInvariant();
        return type != null && type != Binary && MediaType().IsMatch(type) ? type : TypeOf(name) ?? Binary;
    }

    private static string? TypeOf(string name) => Types.TryGetContentType(name, out var found) ? found : null;

    private static byte[] Decode(string base64)
    {
        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            throw InvalidAttachment("base64 must be standard base64.");
        }
    }

    // Accept bare addresses only so that header text can never carry additional fields.
    internal static string[] Addresses(string field, string[]? values)
    {
        var result = new List<string>();
        foreach (var raw in values ?? [])
        {
            var value = raw?.Trim() ?? "";
            if (!IsAddress(value))
            {
                throw Invalid(field, "Use bare email addresses, such as name@example.com.");
            }
            result.Add(value);
        }
        return result.ToArray();
    }

    internal static bool IsAddress(string value) =>
        value.Length is > 0 and <= 254
        && !value.Any(c => char.IsControl(c) || c is ',' or ';' or '<' or '>' or '"' or ' ')
        && MailAddress.TryCreate(value, out var address)
        && address.Address == value
        && address.DisplayName.Length == 0
        && address.Host.Contains('.');

    public static void Validate(MailSettingsRequestDto request)
    {
        if (
            request.TaskListId != null && !ValidTaskId(request.TaskListId)
            || request.TriageEnabled && request.TaskListId == null
            || !ValidZone(request.Zone)
        )
        {
            throw new ApiErrorException("invalid_mail_settings");
        }
    }

    public static bool ValidZone(string? zone) =>
        zone is { Length: > 0 and <= 100 }
        && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var found)
        && (found.HasIanaId || zone == "UTC");

    // The same rules apply to task IDs and concrete task list IDs.
    internal static bool ValidTaskId(string? id) =>
        id is { Length: > 0 and <= 512 }
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or ':' or '=');

    internal static bool ValidEventId(string? id) =>
        id is { Length: 32 } && id.All(char.IsAsciiHexDigitLower);

    internal static bool ValidNotification(MailNotificationDto? item) =>
        item != null
        && item.Id != Guid.Empty
        && item.CreatedUtc != default
        && item.CreatedUtc.Offset == TimeSpan.Zero
        && item.Title is { Length: > 0 and <= 200 }
        && ActivityDetail.Valid(item.Title)
        && !item.Title.Any(char.IsControl)
        && (
            item.Kind switch
            {
                "task" => ValidTaskId(item.ListId) && ValidTaskId(item.RecordId),
                "event" => item.ListId == null && ValidEventId(item.RecordId),
                _ => false,
            }
        );

    // Puts a new record first. The bell shows a record once, also when its email arrives again.
    internal static MailNotificationDto[] Notify(
        MailNotificationDto[] current,
        MailNotificationDto receipt
    ) =>
        current.Any(item =>
            item.Id == receipt.Id
            || (
                item.Kind == receipt.Kind
                && item.ListId == receipt.ListId
                && item.RecordId == receipt.RecordId
            )
        )
            ? current
            : [receipt, .. current];

    internal static ApiErrorException Invalid(string field, string reason) =>
        ApiErrorException.Rejected("invalid_mail", field, reason);

    private static ApiErrorException InvalidAttachment(string reason) =>
        ApiErrorException.Rejected("invalid_mail_attachment", "attachments", reason);

    internal static ApiErrorException TooLarge(int files, long bytes) =>
        TooLarge($"Use at most {files} files and {bytes / (1024 * 1024)} MiB in total.");

    internal static ApiErrorException TooLarge(string reason) =>
        new("mail_attachments_too_large", 413)
        {
            Details = new Dictionary<string, object?> { ["field"] = "attachments", ["reason"] = reason },
        };
}
