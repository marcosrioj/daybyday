using MediatR;

namespace DayByDay.Automation;

internal sealed class ListRoutinesQueryHandler(RoutineStore store) : IRequestHandler<ListRoutinesQuery, Routine[]>
{
    public async Task<Routine[]> Handle(ListRoutinesQuery request, CancellationToken ct)
    {
        await using var tx = await store.Begin(ct);
        var rows = await store.All(ct);
        await tx.CommitAsync(ct);
        return rows.Select(store.ToView).OrderBy(x => x.Name).ToArray();
    }
}
