namespace DayByDay.Operations.Worker.Business.Watchdog.Abstractions;

public interface IWatchdogProcessorService
{
    Task Process(CancellationToken ct);
}
