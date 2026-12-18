using DayByDay.Operations.Worker.Business.Watchdog.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace DayByDay.Api.Host.Hubs;

internal sealed class PlanningChangePublisher(IHubContext<Changes> hub) : IPlanningChangePublisher
{
    public Task Publish(Guid itemId, CancellationToken ct) =>
        hub.Clients.All.SendAsync("changed", "planning", itemId, ct);
}
