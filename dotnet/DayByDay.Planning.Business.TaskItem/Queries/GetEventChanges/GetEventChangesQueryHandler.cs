using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetEventChanges;

// Events that changed after an instant. A cancelled date of a series counts as a deletion.
internal sealed class GetEventChangesQueryHandler(EventStore store)
    : IRequestHandler<GetEventChangesQuery, CalendarChangePageDto>
{
    public async Task<CalendarChangePageDto> Handle(GetEventChangesQuery query, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var rows = await db
            .Events.AsNoTracking()
            .Where(row => row.UserId == store.UserId && row.UpdatedUtc >= query.SinceUtc)
            .OrderBy(row => row.UpdatedUtc)
            .ThenBy(row => row.Id)
            .Take(EventRules.MaxEvents + 1)
            .ToArrayAsync(ct);
        if (rows.Length > EventRules.MaxEvents)
        {
            throw EventRules.InvalidRange(
                "since",
                $"More than {EventRules.MaxEvents} events changed since then. Start again from now."
            );
        }
        return new(
            rows.Select(row => new CalendarChangeDto(
                    EventStore.IdOf(row),
                    row.Title,
                    row.DeletedUtc != null || row.Cancelled,
                    row.CreatedUtc,
                    row.UpdatedUtc
                ))
                .ToArray()
        );
    }
}
