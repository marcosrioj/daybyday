using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteAttachment;

// The row goes first and the stored file after it, so a file that is already gone can still be deleted here.
internal sealed class DeleteAttachmentCommandHandler(
    TaskStore store,
    AttachmentStore attachments,
    IChangeLog? log = null
) : IRequestHandler<DeleteAttachmentCommand, bool>
{
    public async Task<bool> Handle(DeleteAttachmentCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var row = await attachments.Find(db, command.AttachmentId, command.MissingScope, ct);
        var target = await attachments.LogTarget(db, row.OwnerKind, row.OwnerId, ct);
        db.Attachments.Remove(row);
        await db.SaveChangesAsync(ct);
        await attachments.Forget(row.StorageKey);
        if (log != null)
        {
            await log.Record("attachment_delete", target, new FieldChange("Attachment", row.FileName, null));
        }
        return true;
    }
}
