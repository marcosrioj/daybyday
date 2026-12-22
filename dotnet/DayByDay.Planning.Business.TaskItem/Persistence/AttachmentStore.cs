using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Storage;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Files attached to a task, an event or a question. The database keeps the name, type, size and hash. The bytes live in the
// object store. A file is
// stored before its row is saved and deleted after its row is removed, so the table never names a missing file. A
// failure between the two steps can leave an unreferenced file, which the storage check in Admin lists and removes.
internal sealed class AttachmentStore(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    IObjectStore store,
    TaskStore tasks,
    EventStore events,
    IAttachmentOwners? owners = null,
    IChangeLog? log = null
)
{
    public const int MaxBytes = 10 * 1024 * 1024;
    public const int MaxPerRecord = 20;

    private Guid UserId => user.UserId;

    private static string Kind(string kind) =>
        kind is "task" or "event" or "question"
            ? kind
            : throw TaskFilter.Invalid("kind", "Use task, event or question.");

    // An occurrence of a series shares the series' attachments.
    private async Task<Guid> Owner(PlanningDbContext db, string kind, string id, CancellationToken ct)
    {
        switch (Kind(kind))
        {
            case "task":
                return (await tasks.FindTask(db, id, false, ct) ?? throw TaskStore.Missing()).Id;
            case "event":
                var target = await events.Resolve(db, id, false, ct);
                return (target.Series ?? target.Stored!).Id;
            default:
                if (
                    owners == null
                    || !Guid.TryParse(id, out var question)
                    || !await owners.Exists("question", question, ct)
                )
                {
                    throw new ApiErrorException("question_missing", 404);
                }
                return question;
        }
    }

    // The name of the owner in the activity log.
    private async Task<string> LogTarget(PlanningDbContext db, string kind, Guid owner, CancellationToken ct)
    {
        if (kind == "task")
        {
            var task = await db
                .Tasks.AsNoTracking()
                .FirstOrDefaultAsync(row => row.UserId == UserId && row.Id == owner, ct);
            return task == null ? $"task={owner:D}" : TaskStore.LogTarget(task);
        }
        return kind == "event" ? $"primary event={owner:N}" : $"question={owner:D}";
    }

    internal static string FileName(string? name)
    {
        var value = name?.Trim() ?? "";
        if (
            value.Length is < 1 or > 255
            || value.Any(c => char.IsControl(c) || c is '/' or '\\' or '"')
            || value is "." or ".."
        )
        {
            throw Invalid("fileName", "Use a name of 1 to 255 characters without slashes or quotes.");
        }
        return value;
    }

    private static byte[] Bytes(AttachmentCreateRequestDto request)
    {
        if ((request.Text == null) == (request.ContentBase64 == null))
        {
            throw Invalid("contentBase64", "Send either text or contentBase64.");
        }
        byte[] content;
        try
        {
            content =
                request.Text != null
                    ? Encoding.UTF8.GetBytes(request.Text)
                    : Convert.FromBase64String(request.ContentBase64!);
        }
        catch (FormatException)
        {
            throw Invalid("contentBase64", "Use standard base64.");
        }
        return content.Length is >= 1 and <= MaxBytes
            ? content
            : throw Invalid("contentBase64", $"A file holds 1 to {MaxBytes} bytes.");
    }

    private static ApiErrorException Invalid(string field, string reason) =>
        ApiErrorException.Rejected("invalid_attachment", field, reason);

    private static AttachmentDto ToDto(AttachmentEntry row) =>
        new(
            row.Id.ToString("D"),
            row.OwnerKind,
            row.OwnerId.ToString("D"),
            row.FileName,
            row.ContentType,
            row.SizeBytes,
            row.Sha256,
            row.CreatedUtc
        );

    public async Task<string> Add(
        string kind,
        string id,
        AttachmentCreateRequestDto request,
        CancellationToken ct
    )
    {
        var name = FileName(request.FileName);
        var type = string.IsNullOrWhiteSpace(request.ContentType)
            ? request.Text != null
                ? "text/plain; charset=utf-8"
                : "application/octet-stream"
            : request.ContentType.Trim();
        if (type.Length > 255 || type.Any(char.IsControl))
        {
            throw Invalid("contentType", "Use a media type, such as text/plain.");
        }
        var content = Bytes(request);
        await using var db = await factory.CreateDbContextAsync(ct);
        var owner = await Owner(db, kind, id, ct);
        if (
            await db.Attachments.CountAsync(
                row => row.UserId == UserId && row.OwnerKind == kind && row.OwnerId == owner,
                ct
            ) >= MaxPerRecord
        )
        {
            throw Invalid("ownerId", $"A record holds at most {MaxPerRecord} files.");
        }
        var target = await LogTarget(db, kind, owner, ct);
        var attachmentId = Guid.NewGuid();
        var key = AttachmentKeys.For(UserId, attachmentId);
        var row = new AttachmentEntry
        {
            Id = attachmentId,
            UserId = UserId,
            OwnerKind = kind,
            OwnerId = owner,
            FileName = name,
            ContentType = type,
            SizeBytes = content.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
            StorageKey = key,
            CreatedUtc = clock.GetUtcNow(),
        };
        await store.Put(key, content, type, ct);
        try
        {
            db.Attachments.Add(row);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await Forget(key);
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
        return row.Id.ToString("D");
    }

    public async Task<AttachmentDto[]> List(string kind, string id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var owner = await Owner(db, kind, id, ct);
        return (
            await db
                .Attachments.AsNoTracking()
                .Where(row => row.UserId == UserId && row.OwnerKind == kind && row.OwnerId == owner)
                .OrderBy(row => row.CreatedUtc)
                .ThenBy(row => row.Id)
                .Select(row => new
                {
                    row.Id,
                    row.OwnerKind,
                    row.OwnerId,
                    row.FileName,
                    row.ContentType,
                    row.SizeBytes,
                    row.Sha256,
                    row.CreatedUtc,
                })
                .ToArrayAsync(ct)
        )
            .Select(row => new AttachmentDto(
                row.Id.ToString("D"),
                row.OwnerKind,
                row.OwnerId.ToString("D"),
                row.FileName,
                row.ContentType,
                row.SizeBytes,
                row.Sha256,
                row.CreatedUtc
            ))
            .ToArray();
    }

    public async Task<AttachmentContentDto> Read(string attachmentId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = Guid.TryParse(attachmentId, out var id)
            ? await db
                .Attachments.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct)
            : null;
        if (row == null)
        {
            throw new ApiErrorException("attachment_missing", 404);
        }
        var content = await store.Get(row.StorageKey, ct);
        // A file that is gone or no longer matches its hash is reported, never returned as if it were whole.
        if (
            content == null
            || content.Length != row.SizeBytes
            || Convert.ToHexStringLower(SHA256.HashData(content)) != row.Sha256
        )
        {
            throw new ApiErrorException("attachment_unavailable", 503);
        }
        return new(ToDto(row), Convert.ToBase64String(content));
    }

    // Removes a stored file that no row names. A failure here only leaves a file for the storage check to find.
    private async Task Forget(string key)
    {
        try
        {
            await store.Delete(key, CancellationToken.None);
        }
        catch (ApiErrorException)
        {
            // The provider is unavailable. The file stays until it is swept.
        }
    }

    public async Task<bool> Delete(string attachmentId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = Guid.TryParse(attachmentId, out var id)
            ? await db.Attachments.FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct)
            : null;
        if (row == null)
        {
            throw new ApiErrorException("attachment_missing", 404);
        }
        var target = await LogTarget(db, row.OwnerKind, row.OwnerId, ct);
        db.Attachments.Remove(row);
        await db.SaveChangesAsync(ct);
        await Forget(row.StorageKey);
        if (log != null)
        {
            await log.Record("attachment_delete", target, new FieldChange("Attachment", row.FileName, null));
        }
        return true;
    }
}
