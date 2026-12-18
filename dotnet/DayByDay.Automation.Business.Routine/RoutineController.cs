using DayByDay.Security;
using DayByDay.Planning;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DayByDay.Automation;

public static class Registration
{
    public static IServiceCollection AddRoutineBusiness(this IServiceCollection services)
    {
        services.AddMediatR(o => o.RegisterServicesFromAssembly(typeof(Registration).Assembly));
        return services.AddScoped<RoutineStore>().AddScoped<Execution>().AddScoped<Evaluation>()
            .AddScoped<RoutineService>().AddHostedService<Scheduler>();
    }
}

public record ListRoutinesQuery : IRequest<Routine[]>;
public record ListRunsQuery : IRequest<Run[]>;
public record SaveRoutineCommand(Routine Value, bool Create) : IRequest<Guid>;
public record RequestRunCommand(Guid RoutineId, RunRequest Request) : IRequest<Guid>;
public record DecideCommand(Guid Id, string Action) : IRequest<bool>;
public record TickCommand : IRequest<bool>;

internal sealed class RoutineQueries(RoutineStore store) : IRequestHandler<ListRoutinesQuery, Routine[]>, IRequestHandler<ListRunsQuery, Run[]>
{
    public async Task<Routine[]> Handle(ListRoutinesQuery request, CancellationToken ct)
    {
        await using var tx = await store.Begin(ct);
        var rows = await store.All(ct);
        await tx.CommitAsync(ct);
        return rows.Select(store.ToView).OrderBy(x => x.Name).ToArray();
    }
    public async Task<Run[]> Handle(ListRunsQuery request, CancellationToken ct)
    {
        await using var tx = await store.Begin(ct);
        var result = await store.Runs(ct);
        await tx.CommitAsync(ct);
        return result;
    }
}
internal sealed class SaveRoutineCommandHandler(RoutineStore store) : IRequestHandler<SaveRoutineCommand, Guid>
{
    public async Task<Guid> Handle(SaveRoutineCommand command, CancellationToken ct)
    {
        var r = command.Value;
        var schedule = store.Prepare(r);
        await using var tx = await store.Begin(ct);
        var rows = await store.All(ct);
        if (command.Create ? (rows.Count >= 64 || r.Version != 0) : !rows.Any(x => x.Id == r.Id && x.Version == r.Version && x.Kind == r.Kind))
            throw ApiErrorException.Conflict;
        await store.Store(schedule, command.Create, ct);
        await tx.CommitAsync(ct);
        return r.Id;
    }
}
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
internal sealed class DecideCommandHandler(RoutineStore store, Execution engine, PlanningTransaction planning) : IRequestHandler<DecideCommand, bool>
{
    public async Task<bool> Handle(DecideCommand command, CancellationToken ct)
    {
        await using var tx = await store.Begin(ct);
        await planning.Join(tx, ct);
        await engine.Act(command.Id, command.Action, await store.All(ct), ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
internal sealed class TickCommandHandler(RoutineStore store, Execution engine, PlanningTransaction planning) : IRequestHandler<TickCommand, bool>
{
    public async Task<bool> Handle(TickCommand command, CancellationToken ct)
    {
        await using var tx = await store.Begin(ct);
        await planning.Join(tx, ct);
        await engine.Tick(store, await store.All(ct), ct);
        await tx.CommitAsync(ct);
        return true;
    }
}

public sealed class RoutineService(ISender sender)
{
    public Task<bool> Process(CancellationToken ct) => sender.Send(new TickCommand(), ct);
    public Task<Run[]> Runs(CancellationToken ct) => sender.Send(new ListRunsQuery(), ct);
    public Task<Routine[]> List(CancellationToken ct) => sender.Send(new ListRoutinesQuery(), ct);
    public Task<Guid> Save(Routine value, bool create, CancellationToken ct) => sender.Send(new SaveRoutineCommand(value, create), ct);
    public Task<Guid> Run(Guid id, RunRequest body, CancellationToken ct) => sender.Send(new RequestRunCommand(id, body), ct);
    public Task<bool> Decide(Guid id, string decision, CancellationToken ct) => sender.Send(new DecideCommand(id, decision), ct);
}
internal sealed class Scheduler(IServiceScopeFactory scopes, TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<RoutineService>().Process(ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Console.Error.WriteLine($"scheduler {Guid.NewGuid()} {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(10), clock, ct);
            }
        }
    }
}

[ApiController, Route("api/automation")]
public sealed class RoutineController(RoutineService service, TimeProvider clock) : ControllerBase
{
    [HttpGet("routines")] public Task<Routine[]> List(CancellationToken ct) => service.List(ct);
    [HttpPost("preview")] public DateTimeOffset[] Preview(Trigger request) => Timeline.Preview(request.Cron, request.Zone, clock.GetUtcNow());
    [HttpPost("routines"), ProducesResponseType<Guid>(201)] public async Task<ActionResult<Guid>> Create(Routine body, CancellationToken ct) => StatusCode(201, await service.Save(body, true, ct));
    [HttpPut("routines/{id:guid}")] public Task<Guid> Edit(Guid id, Routine body, CancellationToken ct) => id == body.Id ? service.Save(body, false, ct) : throw ApiErrorException.Conflict;
    [HttpPost("routines/{id:guid}/run"), ProducesResponseType<Guid>(202)] public async Task<ActionResult<Guid>> Run(Guid id, RunRequest body, CancellationToken ct) => Accepted(await service.Run(id, body, ct));
    [HttpGet("runs")] public Task<Run[]> Runs(CancellationToken ct) => service.Runs(ct);
    [HttpPost("runs/{id:guid}/approve")] public Task<bool> Approve(Guid id, CancellationToken ct) => service.Decide(id, "approve", ct);
    [HttpPost("runs/{id:guid}/reject")] public Task<bool> Reject(Guid id, CancellationToken ct) => service.Decide(id, "reject", ct);
    [HttpPost("runs/{id:guid}/cancel")] public Task<bool> Cancel(Guid id, CancellationToken ct) => service.Decide(id, "cancel", ct);
}
