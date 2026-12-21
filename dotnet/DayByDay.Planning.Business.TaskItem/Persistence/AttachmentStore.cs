using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Files attached to a task, an event or a question. The bytes live in the database and in its backups.
internal sealed class AttachmentStore(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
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
            : throw new ApiErrorException("invalid_filter")
            {
                Details = new Dictionary<string, object?>
                {
                    ["field"] = "kind",
                    ["reason"] = "Use task, event or question.",
                },
            };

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

    internal static string FileName(string? name)
    {
        var value = name?.Trim() ?? "";
        if (
            value.Length is < 1 or > 255
            || value.Any(c => char.IsControl(c) || c is '/' or '\\' or '"')
            || value is "." or ".."
        )
        {
            throw new ApiErrorException("invalid_attachment")
            {
                Details = new Dictionary<string, object?>
                {
                    ["field"] = "fileName",
                    ["reason"] = "Use a name of 1 to 255 characters without slashes or quotes.",
                },
            };
        }
        return value;
    }

    private static byte[] Bytes(AttachmentCreateRequestDto request)
    {
        if ((request.Text == null) == (request.ContentBase64 == null))
        {
            throw Invalid("Send exactly one of text or contentBase64.");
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
            throw Invalid("contentBase64 is not standard base64.");
        }
        return content.Length is >= 1 and <= MaxBytes
            ? content
            : throw Invalid($"A file holds 1 byte to {MaxBytes} bytes.");
    }

    private static ApiErrorException Invalid(string reason) =>
        new("invalid_attachment") { Details = new Dictionary<string, object?> { ["reason"] = reason } };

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
            throw Invalid("contentType is not valid.");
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
            throw Invalid($"A record holds at most {MaxPerRecord} attachments.");
        }
        var row = new AttachmentEntry
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            OwnerKind = kind,
            OwnerId = owner,
            FileName = name,
            ContentType = type,
            SizeBytes = content.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
            Content = content,
            CreatedUtc = clock.GetUtcNow(),
        };
        db.Attachments.Add(row);
        await db.SaveChangesAsync(ct);
        if (log != null)
        {
            await log.Record(
                "attachment_add",
                $"{kind}={id}",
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
        return row == null
            ? throw new ApiErrorException("attachment_missing", 404)
            : new(ToDto(row), Convert.ToBase64String(row.Content));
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
        db.Attachments.Remove(row);
        await db.SaveChangesAsync(ct);
        if (log != null)
        {
            await log.Record(
                "attachment_delete",
                $"{row.OwnerKind}={row.OwnerId:D}",
                new FieldChange("Attachment", row.FileName, null)
            );
        }
        return true;
    }
}
