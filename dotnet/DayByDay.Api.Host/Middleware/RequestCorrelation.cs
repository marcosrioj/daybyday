namespace DayByDay.Api.Host.Middleware;

public sealed class RequestCorrelation
{
    public Guid Id { get; } = Guid.NewGuid();
}
