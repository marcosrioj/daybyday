namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// A message as a provider returns it. InternalDate is when it arrived, in Unix milliseconds. Payload is the MIME tree.
internal sealed record EmailItem(
    string Id,
    string ThreadId,
    string[]? LabelIds,
    string? Snippet,
    string? InternalDate,
    EmailPart? Payload
);

internal sealed record EmailPart(
    string? MimeType,
    string? Filename,
    EmailHeader[]? Headers,
    EmailBody? Body,
    EmailPart[]? Parts,
    string? PartId = null
);

internal sealed record EmailHeader(string Name, string Value);

// Data is base64url. Large parts carry an AttachmentId instead.
internal sealed record EmailBody(string? Data, string? AttachmentId = null, long Size = 0);

internal sealed record EmailConversation(string Id, EmailItem[]? Messages);

internal sealed record EmailDraftItem(string Id, EmailItem? Message);

internal sealed record EmailSent(string Id, string ThreadId);

internal sealed record EmailIdPage(string[] Ids, string? Next, int Estimate);

internal sealed record EmailLabelColor(string? TextColor, string? BackgroundColor);

internal sealed record EmailLabel(
    string Id,
    string Name,
    string? Type,
    string? LabelListVisibility,
    string? MessageListVisibility,
    EmailLabelColor? Color
);

// A new label or the fields of one to change. A null field is left as it is.
internal sealed record EmailLabelEdit(
    string? Name,
    string? LabelListVisibility,
    string? MessageListVisibility,
    EmailLabelColor? Color
);

internal sealed record EmailWatch(string Position, DateTimeOffset ExpiresUtc);

// One thing that happened to a message of the mailbox. Labels are those of a new message as far as the provider says them, or
// the ones that were added or taken away.
internal sealed record EmailChange(string Kind, string Id, string[] Labels)
{
    public const string Arrived = "arrived";
    public const string Labelled = "labelled";
    public const string Unlabelled = "unlabelled";
    public const string Gone = "gone";
}

// The changes in the order in which they happened. Position is where to go on, and More says that there is more to read now.
internal sealed record EmailChanges(EmailChange[] Items, string Position, bool More);
