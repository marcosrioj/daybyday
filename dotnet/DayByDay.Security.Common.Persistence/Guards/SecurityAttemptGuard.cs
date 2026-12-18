using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Abstractions;

namespace DayByDay.Security.Common.Persistence.Guards;

// All credential attempts share one gate and one backoff window across requests.
internal sealed class SecurityAttemptGuard(ISecurityAuditStore audit, TimeProvider clock)
    : ISecurityAttemptGuard,
        IDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private DateTimeOffset nextAttemptUtc;
    private int errors;

    public async Task<T> Attempt<T>(string scope, Func<Task<T>> action, CancellationToken ct)
    {
        if (!await gate.WaitAsync(0, ct))
        {
            throw new ApiErrorException("rate_limit", 429);
        }

        try
        {
            if (clock.GetUtcNow() < nextAttemptUtc)
            {
                throw new ApiErrorException("rate_limit", 429);
            }

            var id = Guid.NewGuid();
            await audit.Audit(scope, "started", id, ct);
            T result;
            try
            {
                result = await action();
            }
            catch
            {
                nextAttemptUtc = clock
                    .GetUtcNow()
                    .AddSeconds(Math.Min(60, Math.Pow(2, Math.Min(6, errors++))));
                await audit.Audit(scope, "failed", id, ct);
                throw;
            }
            errors = 0;
            await audit.Audit(scope, "ok", id, ct);
            return result;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose() => gate.Dispose();
}
