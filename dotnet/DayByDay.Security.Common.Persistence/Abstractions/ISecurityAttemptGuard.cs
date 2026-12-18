namespace DayByDay.Security.Common.Persistence.Abstractions;

public interface ISecurityAttemptGuard
{
    Task<T> Attempt<T>(string scope, Func<Task<T>> action, CancellationToken ct);
}
