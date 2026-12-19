using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Google;

namespace DayByDay.Mail.Business.Message.Recording;

// Readable names and fields for the activity log of label and mailbox changes.
internal static class MailLabels
{
    // The JSON body for creating or patching a label. Null fields are left out of the request.
    public static object Body(
        string? name,
        string? labelList,
        string? messageList,
        string? background,
        string? text
    ) =>
        new
        {
            name,
            labelListVisibility = labelList,
            messageListVisibility = messageList,
            color = background == null ? null : new { backgroundColor = background, textColor = text },
        };

    public static Dictionary<string, string?> Fields(GoogleMail.Label label) =>
        new()
        {
            ["Name"] = label.Name,
            ["Label list"] = label.LabelListVisibility,
            ["Message list"] = label.MessageListVisibility,
            ["Colour"] = label.Color is { BackgroundColor: { } background, TextColor: { } text }
                ? $"{text} on {background}"
                : null,
        };

    // The owner's label IDs look like Label_12. Resolve them to names. Gmail's own labels are already readable.
    public static async Task<Dictionary<string, string>> Names(
        GoogleMail gmail,
        string token,
        string[] ids,
        CancellationToken ct
    )
    {
        if (!ids.Any(id => id.StartsWith("Label_", StringComparison.Ordinal)))
        {
            return [];
        }
        return (await gmail.Labels(token, ct))
            .Where(label => ids.Contains(label.Id, StringComparer.Ordinal))
            .ToDictionary(
                label => label.Id,
                label => MailCompose.Line(label.Name) ?? label.Id,
                StringComparer.Ordinal
            );
    }

    // The subject of one message or conversation, so that its history says which email changed.
    // Several messages are named by ID only.
    public static async Task<string?> Subject(
        GoogleMail gmail,
        string token,
        string? thread,
        string[] messages,
        CancellationToken ct
    )
    {
        GoogleMail.Message? first =
            thread != null
                ? (await gmail.GetThread(token, thread, full: false, ct)).Messages?.FirstOrDefault()
            : messages.Length == 1 ? await gmail.Metadata(token, messages[0], ct)
            : null;
        return first == null ? null : MailCompose.Line(MailMime.Find(first.Payload, "Subject"));
    }
}
