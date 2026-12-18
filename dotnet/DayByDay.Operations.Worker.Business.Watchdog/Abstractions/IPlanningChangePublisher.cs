namespace DayByDay.Operations.Worker.Business.Watchdog.Abstractions;

public interface IPlanningChangePublisher
{
    Task Publish(Guid itemId, CancellationToken ct);
}
