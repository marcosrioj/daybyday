using MediatR;

namespace DayByDay.Automation;

public sealed class RoutineService(ISender sender)
{
    public Task<bool> Process(CancellationToken ct) => sender.Send(new TickCommand(), ct);
    public Task<Run[]> Runs(CancellationToken ct) => sender.Send(new ListRunsQuery(), ct);
    public Task<Routine[]> List(CancellationToken ct) => sender.Send(new ListRoutinesQuery(), ct);
    public Task<Guid> Save(Routine value, bool create, CancellationToken ct) => sender.Send(new SaveRoutineCommand(value, create), ct);
    public Task<Guid> Run(Guid id, RunRequest body, CancellationToken ct) => sender.Send(new RequestRunCommand(id, body), ct);
    public Task<bool> Decide(Guid id, string decision, CancellationToken ct) => sender.Send(new DecideCommand(id, decision), ct);
}
