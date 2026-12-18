using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;
using ScheduledTask = DayByDay.Planning.Business.TaskItem.Google.GoogleTaskOccurrences.ScheduledTask;

namespace DayByDay.Planning.Business.TaskItem.Commands.CompleteGoogleTaskDay;

internal sealed class CompleteGoogleTaskDayCommandHandler(GoogleTasks tasks, GoogleTaskOccurrences schedules)
    : IRequestHandler<CompleteGoogleTaskDayCommand, string>
{
    // Serialize verification and completion across tabs on this single-owner host.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<string> Handle(CompleteGoogleTaskDayCommand command, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var draft = command.Request;
            var (current, list) = await tasks.ReadDayList(command.Id, draft, ct);
            await ValidateRepeat(current, list, draft, ct);

            // Google owns the repeat. Only the original REST task can be changed.
            ct.ThrowIfCancellationRequested();
            return await tasks.SetCompletion(
                current.Id,
                new(draft.Etag, draft.ListId, draft.DueDate, true),
                ct,
                completeDay: current
            );
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task ValidateRepeat(
        GoogleTaskDto current,
        IReadOnlyList<GoogleTaskDto> list,
        GoogleTaskDayRequestDto draft,
        CancellationToken ct
    )
    {
        var schedule = await schedules.ReadDay(draft.DueDate, ct);
        var link = current.WebLink;
        var matches = schedule.Where(row => row.Occurrence.WebLink == link).ToArray();
        if (
            !IsTaskLink(link)
            || string.IsNullOrWhiteSpace(current.Title)
            || list.Count(t => t.WebLink == link && t.DueDate == current.DueDate) != 1
            || matches is not [{ Occurrence.Completed: false, Rule: not null } row]
            || row.Occurrence.ScheduledDate != current.DueDate
            || row.Occurrence.Title != current.Title
            || row.Occurrence.NextDate != draft.NextDate
        )
        {
            throw new ApiErrorException("google_task_repeat_changed", 409);
        }

        var following = await ReadNext(draft.NextDate, ct);
        var linked = following.Where(t => t.Occurrence.WebLink == link).ToArray();
        if (linked.Length > 0)
        {
            if (
                linked is not [{ Occurrence.Completed: false } next]
                || !SameRepeat(row, next)
                || row.TaskListId != null && next.TaskListId != null && next.TaskListId != row.TaskListId
            )
            {
                throw NextConflict();
            }
            return;
        }

        // Links can change across dates. Compare only native repeats within the same MCP list.
        // Independent tasks, including copies from older versions, are never evidence of a repeat.
        var candidates = following
            .Where(t =>
                t.Rule != null
                && IsTaskLink(t.Occurrence.WebLink)
                && !string.IsNullOrWhiteSpace(row.TaskListId)
                && t.TaskListId == row.TaskListId
                && t.Occurrence.Title == current.Title
            )
            .ToArray();
        if (candidates.Length == 0)
        {
            throw NextUnconfirmed();
        }
        if (
            schedule.Count(t => t.TaskListId == row.TaskListId && SameRepeat(row, t)) != 1
            || candidates.Where(t => SameRepeat(row, t)).ToArray() is not [{ Occurrence.Completed: false }]
        )
        {
            throw NextConflict();
        }
    }

    private async Task<List<ScheduledTask>> ReadNext(DateOnly date, CancellationToken ct)
    {
        if (date == DateOnly.MaxValue)
        {
            throw NextUnconfirmed();
        }
        try
        {
            return await schedules.ReadDay(date, ct);
        }
        catch (ApiErrorException error)
            when (error.Message is "google_task_occurrences_unavailable" or "google_tasks_limit")
        {
            throw NextUnconfirmed();
        }
    }

    private static bool SameRepeat(ScheduledTask current, ScheduledTask next) =>
        next.Occurrence.Title == current.Occurrence.Title
        && next.Rule != null
        && current.Rule?.SameSchedule(next.Rule) == true
        && next.Description == current.Description
        && next.ScheduledTime == current.ScheduledTime
        && next.TimeZone == current.TimeZone;

    private static bool IsTaskLink(string? link) =>
        GoogleLink.Https(link)
            is { Host: "tasks.google.com", Segments: [_, "task/", var id], Query: "", Fragment: "" }
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static ApiErrorException NextUnconfirmed() => new("google_task_next_unconfirmed", 502);

    private static ApiErrorException NextConflict() => new("google_task_next_conflict", 409);
}
