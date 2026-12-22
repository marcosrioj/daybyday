using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;

namespace DayByDay.Mail.Business.Message.Recording;

// Readable names and fields for the activity log of label and mailbox changes.
internal static class MailLabels
{
    public static MailLabelEdit Edit(
        string? name,
        string? labelList,
        string? messageList,
        string? background,
        string? text
    ) => new(name, labelList, messageList, background == null ? null : new MailLabelColor(text, background));

    public static Dictionary<string, string?> Fields(MailLabel label) =>
        new()
        {
            ["Name"] = label.Name,
            ["Label list"] = label.LabelListVisibility,
            ["Message list"] = label.MessageListVisibility,
            ["Colour"] = label.Color is { BackgroundColor: { } background, TextColor: { } text }
                ? $"{text} on {background}"
                : null,
        };

    // Resolves the IDs of the user's own labels to names. System label IDs are already readable.
    public static async Task<Dictionary<string, string>> Names(
        IMailProvider provider,
        string token,
        string[] ids,
        CancellationToken ct
    )
    {
        if (!ids.Any(provider.IsUserLabel))
        {
            return [];
        }
        return (await provider.Labels(token, ct))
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
        IMailProvider provider,
        string token,
        string? thread,
        string[] messages,
        CancellationToken ct
    )
    {
        MailItem? first =
            thread != null
                ? (await provider.GetThread(token, thread, full: false, ct)).Messages?.FirstOrDefault()
            : messages.Length == 1 ? await provider.Metadata(token, messages[0], ct)
            : null;
        return first == null ? null : MailCompose.Line(MailMime.Find(first.Payload, "Subject"));
    }
}
