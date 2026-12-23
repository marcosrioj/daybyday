using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// One partial edit of a task, whichever contract it came from.
internal sealed record TaskEdit(
    Opt<string> ListId,
    Opt<string> Title,
    Opt<string> Description,
    Opt<string> Append,
    Opt<DateOnly?> DueDate,
    Opt<DateOnly?> Deadline,
    Opt<bool> Completed,
    Opt<int?> Priority,
    Opt<int?> Estimate,
    Opt<TaskReminderDto[]?> Reminders,
    Opt<string?> ParentId,
    Opt<string?> Recurrence
)
{
    // Whether the edit completes or reopens the task and changes nothing else.
    public bool OnlyCompletes => Completed.Set && this == Completion(Completed.Value);

    // Only the completed state.
    public static TaskEdit Completion(bool completed) =>
        new(
            Opt<string>.None,
            Opt<string>.None,
            Opt<string>.None,
            Opt<string>.None,
            Opt<DateOnly?>.None,
            Opt<DateOnly?>.None,
            Opt<bool>.Of(completed),
            Opt<int?>.None,
            Opt<int?>.None,
            Opt<TaskReminderDto[]?>.None,
            Opt<string?>.None,
            Opt<string?>.None
        );

    // The original full-update contract: every listed field is sent, so each one is set.
    public static TaskEdit From(TaskUpdateRequestDto request) =>
        new(
            Opt<string>.Of(request.ListId),
            Opt<string>.Of(request.Title),
            Opt<string>.Of(request.Description),
            Opt<string>.None,
            Opt<DateOnly?>.Of(request.DueDate),
            request.ClearDeadline ? Opt<DateOnly?>.Of(null)
                : request.Deadline != null ? Opt<DateOnly?>.Of(request.Deadline)
                : Opt<DateOnly?>.None,
            Opt<bool>.Of(request.Completed),
            request.Priority != null ? Opt<int?>.Of(request.Priority) : Opt<int?>.None,
            request.EstimateMinutes != null ? Opt<int?>.Of(request.EstimateMinutes) : Opt<int?>.None,
            request.Reminders != null
                ? Opt<TaskReminderDto[]?>.Of(request.Reminders)
                : Opt<TaskReminderDto[]?>.None,
            Opt<string?>.None,
            // A rule left out keeps the task's rule. "none" stops it repeating.
            request.Recurrence != null
                ? Opt<string?>.Of(request.Recurrence)
                : Opt<string?>.None
        );

    public static TaskEdit From(TaskPatchDto patch) =>
        new(
            patch.Has(nameof(TaskPatchDto.ListId)) ? Opt<string>.Of(patch.ListId) : Opt<string>.None,
            patch.Has(nameof(TaskPatchDto.Title)) ? Opt<string>.Of(patch.Title) : Opt<string>.None,
            patch.Has(nameof(TaskPatchDto.Description))
                ? Opt<string>.Of(patch.Description)
                : Opt<string>.None,
            patch.Has(nameof(TaskPatchDto.DescriptionAppend))
                ? Opt<string>.Of(patch.DescriptionAppend)
                : Opt<string>.None,
            patch.Has(nameof(TaskPatchDto.DueDate)) ? Opt<DateOnly?>.Of(patch.DueDate) : Opt<DateOnly?>.None,
            patch.ClearDeadline == true ? Opt<DateOnly?>.Of(null)
                : patch.Has(nameof(TaskPatchDto.Deadline)) ? Opt<DateOnly?>.Of(patch.Deadline)
                : Opt<DateOnly?>.None,
            patch.Completed is { } completed ? Opt<bool>.Of(completed) : Opt<bool>.None,
            patch.Has(nameof(TaskPatchDto.Priority)) ? Opt<int?>.Of(patch.Priority) : Opt<int?>.None,
            patch.Has(nameof(TaskPatchDto.EstimateMinutes))
                ? Opt<int?>.Of(patch.EstimateMinutes)
                : Opt<int?>.None,
            patch.Has(nameof(TaskPatchDto.Reminders))
                ? Opt<TaskReminderDto[]?>.Of(patch.Reminders)
                : Opt<TaskReminderDto[]?>.None,
            patch.Has(nameof(TaskPatchDto.ParentId)) ? Opt<string?>.Of(patch.ParentId) : Opt<string?>.None,
            patch.Has(nameof(TaskPatchDto.Recurrence)) ? Opt<string?>.Of(patch.Recurrence) : Opt<string?>.None
        );
}
