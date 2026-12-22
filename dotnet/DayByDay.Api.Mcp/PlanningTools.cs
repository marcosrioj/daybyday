using System.ComponentModel;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

internal sealed class PlanningTools
{
    internal sealed record TaskOccurrencePage(TaskOccurrenceDto[] Occurrences, bool HasMore);

    internal sealed record EventPage(CalendarEventDto[] Events, bool HasMore);

    [McpServerTool(
        Name = "tasks_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Read tasks, narrowed by every filter you send: a date filter leaves out tasks without that date. "
            + "fields=summary leaves out the descriptions."
    )]
    public static async Task<TaskQueryPageDto> Tasks(
        ITasksService service,
        McpInvocation call,
        CancellationToken ct,
        string? listId = null,
        [Description("open, completed or all (default).")] string? status = null,
        [Description("First scheduled day.")] DateOnly? dueFrom = null,
        [Description("Last scheduled day.")] DateOnly? dueTo = null,
        [Description("First deadline.")] DateOnly? deadlineFrom = null,
        [Description("Last deadline.")] DateOnly? deadlineTo = null,
        [Description("Part of the title or description.")] string? search = null,
        [Description("full (default) or summary.")] string? fields = null,
        int offset = 0,
        int limit = 50,
        string? detail = null
    )
    {
        var page = await service.Search(
            new(listId, status, dueFrom, dueTo, deadlineFrom, deadlineTo, search, fields, offset, limit),
            ct
        );
        call.Outcome = $"Returned {page.Tasks.Length} tasks.";
        return page;
    }

    [McpServerTool(
        Name = "task_get",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Read one task in full by its ID.")]
    public static async Task<TaskDto> GetTask(
        ITasksService service,
        McpInvocation call,
        string id,
        CancellationToken ct,
        string? detail = null
    )
    {
        var task = await service.Find(id, ct);
        call.Outcome = "Returned one task.";
        return task;
    }

    [McpServerTool(
        Name = "task_occurrences",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Read the dates that open repeating tasks fall on, for up to 62 days. "
            + "Only a task's own dueDate can be completed: the later dates open one at a time."
    )]
    public static async Task<TaskOccurrencePage> TaskOccurrences(
        ITasksService service,
        McpInvocation call,
        [Description("First day.")] DateOnly from,
        [Description("The day after the last one.")] DateOnly to,
        CancellationToken ct,
        int offset = 0,
        int limit = 50,
        string? detail = null
    )
    {
        ValidatePage(offset, limit);
        var page = await service.Occurrences(from, to, ct);
        var rows = page.Occurrences.Skip(offset).Take(limit).ToArray();
        call.Outcome = $"Returned {rows.Length} task occurrences.";
        return new(rows, page.Occurrences.Length - offset > limit);
    }

    [McpServerTool(
        Name = "task_create",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Create a task, or a subtask with parentId. "
            + "For a task that is already there it returns that task and creates nothing."
    )]
    public static async Task<string> CreateTask(
        ITasksService service,
        McpInvocation call,
        [Description(
            "dueDate is the scheduled day and deadline the last one, which a repeating task cannot have. "
                + "priority goes from 0 (none) to 3 (high), reminders holds up to 10 instants and recurrence is an RRULE. "
                + "provider and externalId name the email or the event the task comes from."
        )]
            TaskCreateRequestDto task,
        string detail,
        CancellationToken ct,
        string? idempotencyKey = null
    ) => call.CreatedTask(await service.Create(task, ct));

    [McpServerTool(
        Name = "tasks_batch_create",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Create 1 to 100 tasks in one call. Each item is {task} with the fields of task_create.")]
    public static async Task<BatchOutcome<TaskBatchResultDto>> CreateTasks(
        ITasksService service,
        McpInvocation call,
        TaskBatchCreateItemDto[] items,
        string detail,
        CancellationToken ct,
        string? idempotencyKey = null
    ) =>
        call.Batched(
            await service.CreateBatch(items, ct),
            result => result.Ok,
            result => result.Existing == true
        );

    [McpServerTool(
        Name = "tasks_batch_update",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Edit 1 to 100 tasks in one call. Each item is {id, task} with the fields of task_update.")]
    public static async Task<BatchOutcome<TaskBatchResultDto>> UpdateTasks(
        ITaskPatchService service,
        McpInvocation call,
        TaskPatchItemDto[] items,
        string detail,
        CancellationToken ct
    ) => call.Batched(await service.PatchBatch(items, ct), result => result.Ok);

    [McpServerTool(
        Name = "tasks_batch_delete",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Delete 1 to 100 tasks in one call, with their subtasks, after the user confirms. "
            + "One undo_last brings them all back."
    )]
    public static async Task<BatchOutcome<TaskBatchResultDto>> DeleteTasks(
        ITasksService service,
        McpInvocation call,
        TaskBatchDeleteItemDto[] items,
        string detail,
        CancellationToken ct
    ) => call.Batched(await service.DeleteBatch(items, ct), result => result.Ok);

    [McpServerTool(
        Name = "task_update",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Edit a task, sending its latest etag and only the fields to change. "
            + "descriptionAppend adds text after the description and keeps what is there."
    )]
    public static Task<string> UpdateTask(
        ITaskPatchService service,
        McpInvocation call,
        string id,
        [Description("The fields of task_create, each one optional, with the etag. listId moves the task.")]
            TaskPatchDto task,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = "Task saved.";
        return service.Patch(id, task, ct);
    }

    [McpServerTool(
        Name = "task_completion",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Complete or reopen one task, after you check its date. A repeating task then opens on its next date."
    )]
    public static Task<string> SetTaskCompletion(
        ITasksService service,
        McpInvocation call,
        string id,
        [Description("dueDate is the date the task has now, or null.")] TaskCompletionRequestDto completion,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = completion.Completed ? "Task completed." : "Task reopened.";
        return service.SetCompletion(id, completion, ct);
    }

    [McpServerTool(
        Name = "task_delete",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Delete a task and its subtasks after the user confirms. undo_last brings them back.")]
    public static Task<bool> DeleteTask(
        ITasksService service,
        McpInvocation call,
        string id,
        string listId,
        string etag,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = "Task deleted.";
        return service.Delete(id, listId, etag, ct);
    }

    [McpServerTool(
        Name = "task_list_create",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Create a task list and return its ID. Each list has a name of its own.")]
    public static async Task<string> CreateTaskList(
        ITaskListService service,
        McpInvocation call,
        string title,
        string detail,
        CancellationToken ct
    )
    {
        var id = await service.Create(title, ct);
        call.Outcome = "Task list created.";
        return id;
    }

    [McpServerTool(
        Name = "task_list_rename",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description("Rename a task list. Its tasks stay in it.")]
    public static async Task<string> RenameTaskList(
        ITaskListService service,
        McpInvocation call,
        string id,
        string title,
        string detail,
        CancellationToken ct
    )
    {
        var done = await service.Rename(id, title, ct);
        call.Outcome = "Task list renamed.";
        return done;
    }

    [McpServerTool(
        Name = "task_list_delete",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Delete a task list after the user confirms. "
            + "One that still holds tasks needs moveToListId to keep them or deleteTasks to delete them."
    )]
    public static async Task<bool> DeleteTaskList(
        ITaskListService service,
        McpInvocation call,
        string id,
        string detail,
        CancellationToken ct,
        string? moveToListId = null,
        bool deleteTasks = false
    )
    {
        var result = await service.Delete(id, moveToListId, deleteTasks, ct);
        call.Outcome = "Task list deleted.";
        return result;
    }

    [McpServerTool(
        Name = "events_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Read calendar events for up to 62 days, one row for each date of a repeating event. "
            + "Use the id of a row in every other call, and seriesId only to group rows."
    )]
    public static async Task<EventPage> Events(
        ICalendarService service,
        McpInvocation call,
        [Description("First day.")] DateOnly from,
        [Description("The day after the last one.")] DateOnly to,
        [Description("IANA time zone, such as America/Vancouver.")] string zone,
        CancellationToken ct,
        [Description("Part of the title, description or location.")] string? search = null,
        int offset = 0,
        int limit = 50,
        string? detail = null
    )
    {
        var page = await service.Search(new(from, to, zone, search, offset, limit), ct);
        call.Outcome = $"Returned {page.Events.Length} events.";
        return new(page.Events, page.HasMore);
    }

    [McpServerTool(
        Name = "event_create",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Create an event on the primary calendar and return its ID. "
            + "For an event that is already there it returns that event and creates nothing."
    )]
    public static async Task<string> CreateEvent(
        ICalendarService service,
        McpInvocation call,
        [Description(
            "id is a new UUID in lowercase without dashes. Send startUtc with endUtc, or dueDate with endDate for whole "
                + "days, where endDate is the day after the last one. colorId is 1 to 11 or default, transparency opaque or "
                + "transparent, and reminderMode default, none or custom with reminders by email or popup. recurrence is "
                + "none, daily, weekly, monthly or yearly, with recurrenceCount or recurrenceUntil as its end and MO to SU "
                + "in recurrenceDays. provider and externalId name the email or the other calendar's event it comes from."
        )]
            CalendarCreateRequestDto @event,
        string detail,
        CancellationToken ct,
        string? idempotencyKey = null
    ) => call.CreatedEvent(await service.Create(@event, ct));

    [McpServerTool(
        Name = "event_update",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Edit an event, one date of a repeating event, or the whole series with scope series. "
            + "A series edit of the times or the rule also replaces the dates that were edited alone."
    )]
    public static Task<string> UpdateEvent(
        IEventPatchService service,
        McpInvocation call,
        [Description(
            "The fields of event_create, each one optional, with the id and etag of the row from events_list. "
                + "scope is occurrence (default) or series, which a change of recurrence needs."
        )]
            EventPatchDto @event,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = @event.Scope == "series" ? "Event series updated." : "Event updated.";
        return service.Patch(
            @event.Id
                ?? throw ApiErrorException.Rejected(
                    "invalid_calendar_event",
                    "event.id",
                    "Send the id of the row from events_list."
                ),
            @event,
            ct
        );
    }

    [McpServerTool(
        Name = "event_completion",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Complete or reopen one event, or one date of a repeating event. Use the id of the row from events_list."
    )]
    public static Task<string> SetEventCompletion(
        ICalendarService service,
        McpInvocation call,
        string id,
        CalendarCompletionRequestDto completion,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = completion.Completed
            ? "Calendar occurrence completed."
            : "Calendar occurrence reopened.";
        return service.SetCompletion(id, completion, ct);
    }

    [McpServerTool(
        Name = "event_delete",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Delete an event, or one date of a repeating event, after the user confirms. undo_last brings it back."
    )]
    public static Task<bool> DeleteEvent(
        ICalendarService service,
        McpInvocation call,
        string id,
        string etag,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = "Event deleted.";
        return service.Delete(id, etag, ct);
    }

    [McpServerTool(
        Name = "events_batch_delete",
        ReadOnly = false,
        Destructive = true,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Delete 1 to 100 events, or dates of repeating events, in one call after the user confirms. "
            + "One undo_last brings them all back."
    )]
    public static async Task<BatchOutcome<CalendarBatchResultDto>> DeleteEvents(
        ICalendarService service,
        McpInvocation call,
        CalendarBatchDeleteItemDto[] items,
        string detail,
        CancellationToken ct
    ) => call.Batched(await service.DeleteBatch(items, ct), result => result.Ok);

    private static void ValidatePage(int offset, int limit)
    {
        if (offset < 0)
        {
            throw ApiErrorException.Rejected("invalid_page", "offset", "Use 0 or more.");
        }
        if (limit is < 1 or > 100)
        {
            throw ApiErrorException.Rejected("invalid_page", "limit", "Use 1 to 100.");
        }
    }
}
