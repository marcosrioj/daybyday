using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CompleteGoogleTaskDay;

internal sealed class CompleteGoogleTaskDayCommandHandler(GoogleTasks tasks, GoogleTaskOccurrences schedules)
    : IRequestHandler<CompleteGoogleTaskDayCommand, string>
{
    // Google assigns insert IDs. Serialize the check and insert across tabs on this single-owner host.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<string> Handle(CompleteGoogleTaskDayCommand command, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var draft = command.Request;
            var (current, list) = await tasks.ReadDayList(command.Id, draft, ct);
            await ValidateRepeat(current, list, draft, ct);
            await EnsureNext(current, list, draft.NextDate, ct);

            ct.ThrowIfCancellationRequested();
            try
            {
                // Recheck the original revision and date after verifying the independent task.
                return await tasks.SetCompletion(
                    current.Id,
                    new(draft.Etag, draft.ListId, draft.DueDate, true),
                    ct,
                    completeDay: true
                );
            }
            catch (Exception error) when (error is ApiErrorException or IOException)
            {
                throw new ApiErrorException("google_task_day_unconfirmed", 502);
            }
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
        var schedule = await schedules.List(draft.DueDate, draft.DueDate.AddDays(1), ct);
        var link = current.WebLink;
        var matches = schedule.Occurrences.Where(row => row.WebLink == link).ToArray();
        if (
            !schedule.Connected
            || GoogleLink.Https(link) is not { Host: "tasks.google.com", Segments: [_, "task/", _] }
            || string.IsNullOrWhiteSpace(current.Title)
            || list.Count(t => t.WebLink == link && t.DueDate == current.DueDate) != 1
            || matches is not [{ Completed: false, Recurrence: not null } row]
            || row.ScheduledDate != current.DueDate
            || row.Title != current.Title
            || row.NextDate != draft.NextDate
        )
        {
            throw new ApiErrorException("google_task_repeat_changed", 409);
        }

        // Google supplies a total count but no occurrence number. Do not extend an exhausted series.
        if (row.CountLimited)
        {
            if (draft.NextDate == DateOnly.MaxValue)
            {
                throw new ApiErrorException("google_task_repeat_changed", 409);
            }
            var following = await schedules.List(draft.NextDate, draft.NextDate.AddDays(1), ct);
            if (
                !following.Connected
                || following.Occurrences.Where(t => t.WebLink == link).ToArray()
                    is not [{ Completed: false } next]
                || next.Title != current.Title
            )
            {
                throw new ApiErrorException("google_task_repeat_changed", 409);
            }
        }
    }

    private async Task EnsureNext(
        GoogleTaskDto current,
        IReadOnlyList<GoogleTaskDto> list,
        DateOnly nextDate,
        CancellationToken ct
    )
    {
        // Reconcile a previous attempt before sending a non-idempotent insert. Never pick a task by title alone.
        var candidates = list.Where(t =>
                t.DueDate == nextDate && (t.Title == current.Title || t.WebLink == current.WebLink)
            )
            .ToArray();
        if (candidates.Length > 1 || candidates is [var match] && !IsCopy(current, match, nextDate))
        {
            throw new ApiErrorException("google_task_next_conflict", 409);
        }

        ct.ThrowIfCancellationRequested();
        try
        {
            var id =
                candidates.Length == 1
                    ? candidates[0].Id
                    : await tasks.Create(
                        new(current.ListId, current.Title, current.Description, nextDate, false),
                        ct
                    );
            if (id == current.Id || !IsCopy(current, await tasks.ReadTask(current.ListId, id, ct), nextDate))
            {
                throw ApiErrorException.Conflict;
            }
        }
        catch (Exception error) when (error is ApiErrorException or IOException)
        {
            throw new ApiErrorException("google_task_next_unconfirmed", 502);
        }
    }

    private static bool IsCopy(GoogleTaskDto current, GoogleTaskDto next, DateOnly date) =>
        next.Id != current.Id
        && next.ListId == current.ListId
        && next.DueDate == date
        && !next.Completed
        && !next.ReadOnly
        && next.Title == current.Title
        && next.Description == current.Description
        && next.ParentId == current.ParentId
        && next.Deadline == current.Deadline;
}
