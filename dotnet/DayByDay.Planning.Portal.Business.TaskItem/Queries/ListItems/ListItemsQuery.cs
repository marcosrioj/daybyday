namespace DayByDay.Planning;

public sealed record ListItemsQuery(int Offset, int Limit) : IRequest<TaskItemDto[]>;
public sealed class ListItemsQueryHandler(PlanningDb db, Vault vault) : IRequestHandler<ListItemsQuery, TaskItemDto[]>
{
    public async Task<TaskItemDto[]> Handle(ListItemsQuery request, CancellationToken ct)
    {
        if (request.Offset < 0 || request.Limit is < 1 or > 200)
            throw new ApiErrorException("invalid_page");
        var rows = await db.Items.AsNoTracking().OrderByDescending(x => x.CreatedUtc).ThenBy(x => x.Id)
            .Skip(request.Offset).Take(request.Limit).Select(x => new { x.Id, x.Version, x.Payload }).ToArrayAsync(ct);
        return rows.Select(x => vault.Decrypt<TaskItemDto>($"item/{x.Id}/{x.Version}", x.Payload)).ToArray();
    }
}
