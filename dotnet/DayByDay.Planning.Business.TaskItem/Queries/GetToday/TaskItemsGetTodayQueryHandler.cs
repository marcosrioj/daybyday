using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetToday;

public sealed class TaskItemsGetTodayQueryHandler(TaskPageReader tasks, TimeProvider clock)
    : IRequestHandler<TaskItemsGetTodayQuery, TodayDto>
{
    public async Task<TodayDto> Handle(TaskItemsGetTodayQuery query, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Vancouver");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        if (!LocalTaskFixture.Enabled)
        {
            // Existing MCP grants do not confer access to a newly connected Google account.
            return new TodayDto(today, null, null, false, Available: false);
        }

        var scanned = 0;
        var pending = 0;
        var overdue = 0;
        await foreach (var task in tasks.Read(0, TaskPageReader.PageSize).WithCancellation(ct))
        {
            scanned++;
            if (task.Archived || task.Completed)
            {
                continue;
            }

            if (task.DueDate == today)
            {
                pending++;
            }
            else if (task.DueDate < today)
            {
                overdue++;
            }
        }

        return new TodayDto(today, pending, overdue, scanned == TaskPageReader.PageSize);
    }
}
