namespace DayByDay.Planning;

public sealed record HistoryQuery(Guid Id) : IRequest<TaskItemDto[]>;
public sealed class HistoryQueryHandler(PlanningDb db, Vault vault) : IRequestHandler<HistoryQuery, TaskItemDto[]>
{
    public async Task<TaskItemDto[]> Handle(HistoryQuery request, CancellationToken ct)
    {
        var rows = await db.History.AsNoTracking().Where(x => x.Id == request.Id).OrderByDescending(x => x.Version)
            .Take(100).Select(x => new { x.Version, x.Payload }).ToArrayAsync(ct);
        return rows.Select(x => vault.Decrypt<TaskItemDto>($"history/{request.Id}/{x.Version}", x.Payload)).ToArray();
    }
}
