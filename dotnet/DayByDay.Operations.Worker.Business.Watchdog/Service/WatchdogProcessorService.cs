using DayByDay.Operations.Worker.Business.Watchdog.Abstractions;
using DayByDay.Operations.Worker.Business.Watchdog.Commands.ProcessTick;
using DayByDay.Common.Infrastructure.Telemetry;
using MediatR;

namespace DayByDay.Operations.Worker.Business.Watchdog.Service;

internal sealed class WatchdogProcessorService(ISender sender) : IWatchdogProcessorService
{
    public async Task Process(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Watchdog.ProcessTick");
        await sender.Send(new WatchdogProcessTickCommand(), ct);
    }
}
