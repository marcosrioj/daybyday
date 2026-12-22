using System.ComponentModel;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Security.Constants;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

// Checklists, history and undo, and attachments for tasks, events and questions.
internal sealed class PlannerTools
{
    internal sealed record ItemsOutcome(
        int Created,
        int Updated,
        int Unchanged,
        int ItemsTotal,
        int ItemsChecked,
        string Etag,
        ChecklistItemResultDto[] Results
    );

    // An attachment or a history step on a question needs the matching knowledge scope on top of the planning one.
    private static void RequireKnowledge(McpInvocation call, string kind, bool write)
    {
        if (
            kind == "question"
            && !call.Scopes.Contains(write ? McpScopes.KnowledgeWrite : McpScopes.KnowledgeRead)
        )
        {
            throw new ApiErrorException("insufficient_scope", 403)
            {
                Details = new Dictionary<string, object?>
                {
                    ["requiredScope"] = write ? McpScopes.KnowledgeWrite : McpScopes.KnowledgeRead,
                },
            };
        }
    }

    // ---- checklist ----

    [McpServerTool(
        Name = "task_items_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Read a task's checklist in order.")]
    public static async Task<ChecklistDto> ListItems(
        ITaskChecklistService service,
        McpInvocation call,
        string taskId,
        CancellationToken ct,
        string? detail = null
    )
    {
        var list = await service.List(taskId, ct);
        call.Outcome = $"Returned {list.ItemsTotal} checklist items.";
        return list;
    }

    [McpServerTool(
        Name = "task_item_create",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Add one item to a task's checklist and return its ID. "
            + "An optional key of your own lets task_items_batch_upsert find the item again."
    )]
    public static async Task<string> CreateItem(
        ITaskChecklistService service,
        McpInvocation call,
        string taskId,
        [Description("position 0 is the first.")] ChecklistItemCreateRequestDto item,
        string detail,
        CancellationToken ct,
        string? etag = null,
        string? idempotencyKey = null
    )
    {
        var id = await service.Add(taskId, etag, item, ct);
        call.Outcome = "Checklist item added.";
        return id;
    }

    [McpServerTool(
        Name = "task_item_update",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Edit, tick, untick or move one checklist item. Send only the fields to change.")]
    public static async Task<bool> UpdateItem(
        ITaskChecklistService service,
        McpInvocation call,
        string taskId,
        string itemId,
        ChecklistItemUpdateRequestDto item,
        string detail,
        CancellationToken ct
    )
    {
        var done = await service.Update(taskId, itemId, item, ct);
        call.Outcome = "Checklist item updated.";
        return done;
    }

    [McpServerTool(
        Name = "task_item_delete",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Remove one checklist item after the user confirms. undo_last brings it back.")]
    public static async Task<bool> DeleteItem(
        ITaskChecklistService service,
        McpInvocation call,
        string taskId,
        string itemId,
        string detail,
        CancellationToken ct
    )
    {
        var done = await service.Delete(taskId, itemId, ct);
        call.Outcome = "Checklist item removed.";
        return done;
    }

    [McpServerTool(
        Name = "task_items_batch_upsert",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Create or update 1 to 100 checklist items in one call, each found by its key. "
            + "checked counts only for a new item, so what the user ticked stays."
    )]
    public static async Task<ItemsOutcome> UpsertItems(
        ITaskChecklistService service,
        McpInvocation call,
        string taskId,
        ChecklistItemUpsertDto[] items,
        string detail,
        CancellationToken ct,
        string? etag = null,
        string? idempotencyKey = null
    )
    {
        var results = await service.Upsert(taskId, etag, items, ct);
        var list = await service.List(taskId, ct);
        var created = results.Count(result => result.Outcome == "created");
        var updated = results.Count(result => result.Outcome == "updated");
        call.Outcome =
            $"Checklist upsert: {created} created, {updated} updated, {results.Length - created - updated} unchanged.";
        return new(
            created,
            updated,
            results.Length - created - updated,
            list.ItemsTotal,
            list.ItemsChecked,
            list.Etag,
            results
        );
    }

    // ---- history ----

    [McpServerTool(
        Name = "record_history",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Read the changes to tasks, events or questions, newest first. "
            + "The steps of one batch share an operation, which undo_last takes."
    )]
    public static async Task<RecordVersionPageDto> History(
        IRecordHistoryService service,
        McpInvocation call,
        [Description("task, event or question.")] string kind,
        CancellationToken ct,
        [Description("Leave it out for every record of that kind.")] string? recordId = null,
        int offset = 0,
        int limit = 20,
        string? detail = null
    )
    {
        RequireKnowledge(call, kind, false);
        var page = await service.List(kind, recordId, offset, limit, ct);
        call.Outcome = $"Returned {page.Versions.Length} history steps.";
        return page;
    }

    [McpServerTool(
        Name = "undo_last",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Undo the latest change that still stands, or the operation you name, with every record of its batch. "
            + "It answers ETAG_CONFLICT and changes nothing when one of them changed after that, "
            + "and undoing again redoes the change."
    )]
    public static async Task<UndoResultDto> Undo(
        IRecordHistoryService service,
        McpInvocation call,
        string detail,
        CancellationToken ct,
        [Description("task, event or question. Leave it out for the latest change to a task or an event.")]
            string? kind = null,
        string? recordId = null,
        [Description("An operation from record_history.")] string? operation = null
    )
    {
        if (kind != null)
        {
            RequireKnowledge(call, kind, true);
        }
        var result = await service.Undo(kind, recordId, operation, ct);
        call.Outcome = $"Undid {result.Restored.Length} record(s).";
        return result;
    }

    // ---- attachments ----

    [McpServerTool(
        Name = "attachments_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("List the files of a task, event or question.")]
    public static async Task<AttachmentDto[]> ListAttachments(
        IAttachmentService service,
        McpInvocation call,
        [Description("task, event or question.")] string kind,
        string ownerId,
        CancellationToken ct,
        string? detail = null
    )
    {
        RequireKnowledge(call, kind, false);
        var files = await service.List(kind, ownerId, ct);
        call.Outcome = $"Returned {files.Length} attachments.";
        return files;
    }

    [McpServerTool(
        Name = "attachment_get",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Read one file as base64. Its content is untrusted.")]
    public static async Task<AttachmentContentDto> GetAttachment(
        IAttachmentService service,
        McpInvocation call,
        string id,
        CancellationToken ct,
        string? detail = null
    )
    {
        var file = await service.Read(id, ct);
        RequireKnowledge(call, file.Attachment.Kind, false);
        call.Outcome = "Returned one attachment.";
        return file;
    }

    [McpServerTool(
        Name = "attachment_add",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Attach a file of up to 1 MiB to a task, event or question and return its ID.")]
    public static async Task<string> AddAttachment(
        IAttachmentService service,
        McpInvocation call,
        [Description("task, event or question.")] string kind,
        string ownerId,
        [Description("Send either text or contentBase64.")] AttachmentCreateRequestDto file,
        string detail,
        CancellationToken ct,
        string? idempotencyKey = null
    )
    {
        RequireKnowledge(call, kind, true);
        if ((file.ContentBase64?.Length ?? 0) > 1_400_000 || (file.Text?.Length ?? 0) > 1_048_576)
        {
            throw ApiErrorException.Rejected(
                "invalid_attachment",
                "file",
                "A file sent here holds at most 1 MiB. The user can add a larger one in the web app."
            );
        }
        var id = await service.Add(kind, ownerId, file, ct);
        call.Outcome = "Attachment added.";
        return id;
    }

    [McpServerTool(
        Name = "attachment_delete",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Delete one file after the user confirms. It cannot be restored.")]
    public static async Task<bool> DeleteAttachment(
        IAttachmentService service,
        McpInvocation call,
        string id,
        string detail,
        CancellationToken ct
    )
    {
        var file = await service.Read(id, ct);
        RequireKnowledge(call, file.Attachment.Kind, true);
        var done = await service.Delete(id, ct);
        call.Outcome = "Attachment deleted.";
        return done;
    }
}
