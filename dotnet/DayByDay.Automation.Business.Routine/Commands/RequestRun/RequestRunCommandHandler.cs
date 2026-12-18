using DayByDay.Security;
using MediatR;

namespace DayByDay.Automation;

internal sealed class RequestRunCommandHandler(RoutineStore store, TimeProvider clock) : IRequestHandler<RequestRunCommand, Guid>
{
    public async Task<Guid> Handle(RequestRunCommand command, CancellationToken ct)
    {
        await using var tx = await store.Begin(ct);
        var row = (await store.All(ct)).SingleOrDefault(x => x.Id == command.RoutineId) ?? throw new ApiErrorException("missing_routine", 404);
        await store.Queue(row, command.Request.Id, clock.GetUtcNow(), command.Request.Simulate, true, ct);
        await tx.CommitAsync(ct);
        return command.Request.Id;
    }
}
