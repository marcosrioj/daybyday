namespace DayByDay.Automation.Business.Run.Abstractions;

internal interface IRunProcessorService
{
    Task Process(CancellationToken ct);
}
