namespace DayByDay.Planning;

public sealed record TodayQuery : IRequest<TodayDto>;
public sealed class TodayQueryHandler(ISender mediator, TimeProvider clock) : IRequestHandler<TodayQuery, TodayDto>
{
    public async Task<TodayDto> Handle(TodayQuery request, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Vancouver");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var rows = await mediator.Send(new ListItemsQuery(0, 200), ct);
        var active = rows.Where(x => !x.Archived && !x.Completed).ToArray();
        return new(today, active.Count(x => x.Kind == "task" && x.DueDate == today), active.Count(x => x.Kind == "task" && x.DueDate < today),
            active.Count(x => x.Kind == "event" && TaskRules.LocalDate(x, zone) == today), rows.Length == 200);
    }
}
