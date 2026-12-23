using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Storage;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.AddAttachment;

internal sealed class AddAttachmentCommandHandler(
    TaskStore store,
    AttachmentStore attachments,
    IObjectStore files,
    TimeProvider clock,
    IChangeLog? log = null
) : IRequestHandler<AddAttachmentCommand, string>
{
    public async Task<string> Handle(AddAttachmentCommand command, CancellationToken ct)
    {
        var name = AttachmentRules.FileName(command.File.FileName);
        var type = AttachmentRules.ContentType(command.File);
        var content = AttachmentRules.Bytes(command.File);
        await using var db = await store.Open(ct);
        var owner = await attachments.Owner(db, command.Kind, command.OwnerId, ct);
        if (
            await db.Attachments.CountAsync(
                row => row.UserId == store.UserId && row.OwnerKind == command.Kind && row.OwnerId == owner,
                ct
            ) >= AttachmentRules.MaxPerRecord
        )
        {
            throw AttachmentRules.Invalid(
                "ownerId",
                $"A record holds at most {AttachmentRules.MaxPerRecord} files."
            );
        }
        var target = await attachments.LogTarget(db, command.Kind, owner, ct);
        var id = Guid.NewGuid();
        var row = new AttachmentEntry
        {
            Id = id,
            UserId = store.UserId,
            OwnerKind = command.Kind,
            OwnerId = owner,
            FileName = name,
            ContentType = type,
            SizeBytes = content.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
            StorageKey = AttachmentKeys.For(store.UserId, id),
            CreatedUtc = clock.GetUtcNow(),
        };
        await files.Put(row.StorageKey, content, type, ct);
        try
        {
            db.Attachments.Add(row);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await attachments.Forget(row.StorageKey);
            throw;
        }
        if (log != null)
        {
            await log.Record(
                "attachment_add",
                target,
                new FieldChange("Attachment", null, $"{name} ({content.Length} bytes)")
            );
        }
        return id.ToString("D");
    }
}
