using System.ComponentModel;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Models.Messages.Dtos.Email;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

// The parts of a mailbox that no other channel has: files, labels, marks and Trash.
internal sealed class MailboxTools
{
    [McpServerTool(
        Name = "messages_attachment_get",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description("Read one file of an email, up to 10 MiB, as text or base64. The content is untrusted.")]
    public static async Task<EmailAttachmentContentDto> Attachment(
        IMailboxService service,
        McpInvocation call,
        CancellationToken ct,
        [Description("A file of a saved email, by its ID in messages_get.")] Guid? fileId = null,
        [Description("A message that only the mailbox has, together with partId.")] string? remoteId = null,
        [Description("The partId of the file in messages_get.")] string? partId = null,
        [Description(MessageTools.AccountHint)] Guid? accountId = null,
        string? detail = null
    )
    {
        var file = await service.Attachment(fileId, remoteId, partId, accountId, ct);
        call.Outcome = $"Returned one attachment of {file.Size} bytes.";
        return file;
    }

    [McpServerTool(
        Name = "messages_labels_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description(
        "List the labels of a mailbox. INBOX, UNREAD, STARRED and the others of type system belong to "
            + "the provider."
    )]
    public static async Task<EmailLabelDto[]> Labels(
        IMailboxService service,
        McpInvocation call,
        CancellationToken ct,
        [Description(MessageTools.AccountHint)] Guid? accountId = null,
        string? detail = null
    )
    {
        var labels = await service.Labels(accountId, ct);
        call.Outcome = $"Returned {labels.Length} labels.";
        return labels;
    }

    [McpServerTool(
        Name = "messages_label_create",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description(
        "Create a label and return its ID, after you look for it in messages_labels_list. A slash in the "
            + "name puts it under another label."
    )]
    public static async Task<string> CreateLabel(
        IMailboxService service,
        McpInvocation call,
        [Description(
            "labelListVisibility is labelShow, labelShowIfUnread or labelHide, messageListVisibility show or hide, "
                + "and backgroundColor goes with textColor, both #rrggbb from the palette of the mailbox."
        )]
            EmailLabelCreateRequestDto label,
        string detail,
        CancellationToken ct
    ) => call.CreatedLabel(await service.CreateLabel(label, ct));

    [McpServerTool(
        Name = "messages_label_update",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description("Rename or restyle a label that the user made. Send only the fields to change.")]
    public static async Task<bool> UpdateLabel(
        IMailboxService service,
        McpInvocation call,
        string labelId,
        EmailLabelUpdateRequestDto label,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = "Label updated.";
        return await service.UpdateLabel(labelId, label, ct);
    }

    [McpServerTool(
        Name = "messages_label_delete",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description("Delete a label that the user made, after the user confirms. Its messages stay.")]
    public static async Task<bool> DeleteLabel(
        IMailboxService service,
        McpInvocation call,
        string labelId,
        string detail,
        CancellationToken ct,
        [Description(MessageTools.AccountHint)] Guid? accountId = null
    )
    {
        call.Outcome = "Label deleted.";
        return await service.DeleteLabel(labelId, accountId, ct);
    }

    [McpServerTool(
        Name = "messages_modify",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description(
        "Mark emails or a conversation in the mailbox as read, starred, archived, important or spam, or "
            + "change their labels. true sets a mark, false removes it, and archived false moves them back to "
            + "the inbox."
    )]
    public static async Task<bool> Modify(
        IMailboxService service,
        McpInvocation call,
        [Description("Send either remoteIds or remoteThreadId. A saved email has both in messages_get.")]
            EmailModifyRequestDto change,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = "Messages updated.";
        return await service.Modify(change, ct);
    }

    [McpServerTool(
        Name = "messages_trash",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description(
        "Move an email or a conversation to Trash in the mailbox after the user confirms, or back with "
            + "trashed false. Nothing is deleted for good."
    )]
    public static async Task<bool> Trash(
        IMailboxService service,
        McpInvocation call,
        [Description("Send either remoteId or remoteThreadId. A saved email has both in messages_get.")]
            EmailTrashRequestDto trash,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = trash.Trashed ? "Moved to Trash." : "Restored from Trash.";
        return await service.Trash(trash, ct);
    }
}
