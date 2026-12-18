using MediatR;

namespace DayByDay.Automation;

internal sealed class ListRunsQueryHandler(RoutineStore store) : IRequestHandler<ListRunsQuery, Run[]>
{
    public async Task<Run[]> Handle(ListRunsQuery request, CancellationToken ct)
    {
        await using var tx = await store.Begin(ct);
        var result = await store.Runs(ct);
        await tx.CommitAsync(ct);
        return result;
    }
}
