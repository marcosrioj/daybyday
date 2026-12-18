using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DayByDay.Automation;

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
