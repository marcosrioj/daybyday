using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Common.Domain.BusinessRules.TaskItem;
using DayByDay.Planning.Common.Domain.Models;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetToday;

public sealed class TaskItemsGetTodayQueryHandler(
    PlanningDbContext dbContext,
    Vault vault,
    TimeProvider clock
) : IRequestHandler<TaskItemsGetTodayQuery, TodayDto>
{
    private const int Limit = 200;

    public async Task<TodayDto> Handle(TaskItemsGetTodayQuery query, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Vancouver");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var rows = dbContext
            .Items.AsNoTracking()
            .OrderByDescending(item => item.CreatedUtc)
            .ThenBy(item => item.Id)
            .Take(Limit)
            .Select(item => new
            {
                item.Id,
                item.Version,
                item.Payload,
            });

        // Today only needs counts. Process one encrypted document at a time.
        int scanned = 0,
            pending = 0,
            overdue = 0,
            appointments = 0;
        await foreach (var row in rows.AsAsyncEnumerable().WithCancellation(ct))
        {
            scanned++;
            var item = vault.Decrypt<TaskItemContent>($"item/{row.Id}/{row.Version}", row.Payload);
            if (item.Archived || item.Completed)
            {
                continue;
            }

            if (item.Kind == "task" && item.DueDate == today)
            {
                pending++;
            }

            if (item.Kind == "task" && item.DueDate < today)
            {
                overdue++;
            }

            if (item.Kind == "event" && TaskRules.LocalDate(item.StartUtc, item.DueDate, zone) == today)
            {
                appointments++;
            }
        }

        return new TodayDto(today, pending, overdue, appointments, scanned == Limit);
    }
}
