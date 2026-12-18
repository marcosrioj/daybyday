using DayByDay.Operations.Worker.Business.Watchdog.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DayByDay.Operations.Worker.Business.Watchdog.HostedServices;

internal sealed class WatchdogHostedService(IServiceScopeFactory scopes, TimeProvider clock)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
            await using var scope = scopes.CreateAsyncScope();
            var processor = scope.ServiceProvider.GetRequiredService<IWatchdogProcessorService>();
            await processor.Process(ct);
        }
    }
}
