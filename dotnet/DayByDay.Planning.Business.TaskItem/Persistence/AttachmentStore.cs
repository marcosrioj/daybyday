using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Files attached to a task, an event or a question. The database keeps the name, type, size and hash. The bytes live in
// the object store. A file is stored before its row is saved and deleted after its row is removed, so the table never
// names a missing file. A failure between the two steps can leave an unreferenced file, which the storage check in Admin
// lists and removes.
internal sealed class AttachmentStore(
    TaskStore tasks,
    EventStore events,
    IObjectStore files,
    IAttachmentOwners? owners = null
)
{
    // An occurrence of a series shares the series' attachments.
    public async Task<Guid> Owner(PlanningDbContext db, string kind, string id, CancellationToken ct)
    {
        switch (AttachmentRules.Kind(kind))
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
                    || !await owners.Exists(AttachmentRules.Question, question, ct)
                )
                {
                    throw new ApiErrorException("question_missing", 404);
                }
                return question;
        }
    }

    // A file of the current user. missingScope is the permission that a file of a question needs and the caller does not
    // hold.
    public async Task<AttachmentEntry> Find(
        PlanningDbContext db,
        string attachmentId,
        string? missingScope,
        CancellationToken ct
    )
    {
        var row = Guid.TryParse(attachmentId, out var id)
            ? await db.Attachments.FirstOrDefaultAsync(
                item => item.UserId == tasks.UserId && item.Id == id,
                ct
            )
            : null;
        if (row == null)
        {
            throw new ApiErrorException("attachment_missing", 404);
        }
        return missingScope != null && row.OwnerKind == AttachmentRules.Question
            ? throw ApiErrorException.MissingScope(missingScope)
            : row;
    }

    // The name of the owner in the activity log.
    public async Task<string> LogTarget(PlanningDbContext db, string kind, Guid owner, CancellationToken ct)
    {
        if (kind == "task")
        {
            var task = await db
                .Tasks.AsNoTracking()
                .FirstOrDefaultAsync(row => row.UserId == tasks.UserId && row.Id == owner, ct);
            return task == null ? $"task={owner:D}" : TaskStore.LogTarget(task);
        }
        return kind == "event" ? $"primary event={owner:N}" : $"question={owner:D}";
    }

    public static AttachmentDto ToDto(AttachmentEntry row) =>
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

    // Removes a stored file that no row names. A failure here only leaves a file for the storage check to find.
    public async Task Forget(string key)
    {
        try
        {
            await files.Delete(key, CancellationToken.None);
        }
        catch (ApiErrorException)
        {
            // The provider is unavailable. The file stays until it is swept.
        }
    }
}
