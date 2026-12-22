namespace DayByDay.Mail.Business.Message.Mailbox;

// A message as a provider returns it. InternalDate is when it arrived, in Unix milliseconds. Payload is the MIME tree.
internal sealed record MailItem(
    string Id,
    string ThreadId,
    string[]? LabelIds,
    string? Snippet,
    string? InternalDate,
    MailPart? Payload
);

internal sealed record MailPart(
    string? MimeType,
    string? Filename,
    MailHeader[]? Headers,
    MailBody? Body,
    MailPart[]? Parts,
    string? PartId = null
);

internal sealed record MailHeader(string Name, string Value);

// Data is base64url. Large parts carry an AttachmentId instead.
internal sealed record MailBody(string? Data, string? AttachmentId = null, long Size = 0);

internal sealed record MailConversation(string Id, MailItem[]? Messages);

internal sealed record MailDraftItem(string Id, MailItem? Message);

internal sealed record MailSent(string Id, string ThreadId);

internal sealed record MailIdPage(string[] Ids, string? Next, int Estimate);

internal sealed record MailLabelColor(string? TextColor, string? BackgroundColor);

internal sealed record MailLabel(
    string Id,
    string Name,
    string? Type,
    string? LabelListVisibility,
    string? MessageListVisibility,
    MailLabelColor? Color
);

// A new label or the fields of one to change. A null field is left as it is.
internal sealed record MailLabelEdit(
    string? Name,
    string? LabelListVisibility,
    string? MessageListVisibility,
    MailLabelColor? Color
);

internal sealed record MailWatch(string Position, DateTimeOffset ExpiresUtc);

// A new message and the position just before it, where an interrupted review resumes.
internal sealed record MailArrival(string Id, string Before);

// Latest is the position after everything seen. Next is where to go on when the messages did not all fit.
internal sealed record MailChanges(MailArrival[] Messages, string Latest, string? Next);
