using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;

namespace DayByDay.Messages.Business.Conversation.Email.Recording;

// Readable names and fields for the activity log of label and mailbox changes.
internal static class EmailLabels
{
    public static EmailLabelEdit Edit(
        string? name,
        string? labelList,
        string? messageList,
        string? background,
        string? text
    ) => new(name, labelList, messageList, background == null ? null : new EmailLabelColor(text, background));

    public static Dictionary<string, string?> Fields(EmailLabel label) =>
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
        EmailSession session,
        string[] ids,
        CancellationToken ct
    )
    {
        if (session.Provider is not IEmailLabels labels || !ids.Any(labels.IsUserLabel))
        {
            return [];
        }
        return (await labels.Labels(session.Token, ct))
            .Where(label => ids.Contains(label.Id, StringComparer.Ordinal))
            .ToDictionary(
                label => label.Id,
                label => EmailCompose.Line(label.Name) ?? label.Id,
                StringComparer.Ordinal
            );
    }

    // The subject of one message or conversation, so that its history says which email changed.
    // Several messages are named by ID only.
    public static async Task<string?> Subject(
        EmailSession session,
        string? thread,
        string[] messages,
        CancellationToken ct
    )
    {
        if (session.Provider is not IEmailReader reader)
        {
            return null;
        }
        EmailItem? first =
            thread != null
                ? (await reader.GetThread(session.Token, thread, full: false, ct)).Messages?.FirstOrDefault()
            : messages.Length == 1 ? await reader.Metadata(session.Token, messages[0], ct)
            : null;
        return first == null ? null : EmailCompose.Line(EmailMime.Find(first.Payload, "Subject"));
    }
}
