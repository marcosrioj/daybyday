using System.Globalization;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Email.Recording;

// Puts what was done with email in the activity of the user, linked to the task or event that it is about. Values that look
// like credentials are redacted by the change log. The content of a file is never recorded.
internal sealed class EmailHistory(IChangeLog log)
{
    public const string Target = MessageHistory.Target;

    public Task Record(string action, PlannerItem? item, Guid? message, IEnumerable<FieldChange> fields) =>
        log.Record(
            action,
            item?.Target ?? (message is { } id ? $"{Target} message={id:D}" : Target),
            [.. fields]
        );

    public Task Record(string action, string target, IEnumerable<FieldChange> fields) =>
        log.Record(action, target, [.. fields]);

    // An email that certainly did not go out leaves no entry. One that may have gone out does.
    public Task Sent(string action, PlannerItem? item, MessageSendResultDto sent, EmailLetter letter) =>
        sent.State
            is MessageStates.Draft
                or MessageStates.Failed
                or MessageStates.Cancelled
                or MessageStates.Expired
            ? Task.CompletedTask
            : Record(action, item, sent.MessageId, Outgoing(letter));

    // What every outgoing message records. The log keeps the user's own text. What is quoted stays in the mailbox.
    public static List<FieldChange> Outgoing(EmailLetter letter)
    {
        var fields = new List<FieldChange> { new("From", null, letter.Headers.Sender) };
        fields.AddRange(Values(letter).Select(pair => new FieldChange(pair.Key, null, pair.Value)));
        if (letter.Quotes)
        {
            fields.Add(new("Quoted text", null, "The original message is below the text."));
        }
        return fields;
    }

    public static IEnumerable<FieldChange> Compare(EmailLetter before, EmailLetter after)
    {
        var next = Values(after);
        return Values(before).Select(pair => new FieldChange(pair.Key, pair.Value, next[pair.Key]));
    }

    private static Dictionary<string, string?> Values(EmailLetter letter) =>
        new()
        {
            ["To"] = Text(letter.Headers.To),
            ["Cc"] = Text(letter.Headers.Cc),
            ["Bcc"] = Text(letter.Headers.Bcc),
            ["Subject"] = letter.Headers.Subject.Length == 0 ? null : letter.Headers.Subject,
            ["Body"] = letter.Own.Length == 0 ? null : letter.Own,
            ["Attachments"] = Files(letter),
        };

    private static string? Text(string[] addresses) =>
        addresses.Length == 0 ? null : string.Join(", ", addresses);

    // Names, types and sizes.
    private static string? Files(EmailLetter letter)
    {
        var list = string.Join(
            "; ",
            letter
                .Held.Select(part =>
                    File(
                        EmailCompose.SafeName(part.Filename!),
                        EmailProjection.ContentType(part),
                        part.Body!.Size
                    )
                )
                .Concat(letter.Files.Select(file => File(file.FileName, file.ContentType, file.Data.Length)))
        );
        return list.Length == 0 ? null : list;
    }

    private static string File(string name, string type, long size) =>
        string.Create(CultureInfo.InvariantCulture, $"{name} ({type}, {size:N0} bytes)");
}
