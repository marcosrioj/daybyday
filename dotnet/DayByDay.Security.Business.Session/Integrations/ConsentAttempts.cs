using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Security.Business.Session.Integrations;

// The attempts that are open in this process. A restart ends them.
public sealed class ConsentAttempts(TimeProvider clock) : IDisposable
{
    private const int MaxOpen = 4096;
    private readonly Lock gate = new();
    private readonly Dictionary<string, PendingConsent> open = [];
    private readonly HashSet<PendingConsent> finishing = [];

    public void Open(PendingConsent attempt)
    {
        var state = attempt.Attempt.State;
        lock (gate)
        {
            if (open.Count >= MaxOpen)
            {
                throw new ApiErrorException("rate_limit", 429);
            }
            open.Add(state, attempt);
            attempt.Expiry = clock.CreateTimer(
                Expire,
                state,
                ConsentRules.Lifetime,
                Timeout.InfiniteTimeSpan
            );
        }
    }

    // Takes the attempt out, so it is used once. An attempt that is not the caller's stays open.
    public PendingConsent? Take(string state, Func<PendingConsent, bool> mine)
    {
        lock (gate)
        {
            if (!open.TryGetValue(state, out var attempt) || !mine(attempt) || Expired(attempt))
            {
                return null;
            }
            open.Remove(state);
            attempt.Expiry?.Dispose();
            finishing.Add(attempt);
            return attempt;
        }
    }

    // False once its time ran out or its user disconnected the provider.
    public bool Stands(PendingConsent attempt)
    {
        lock (gate)
        {
            return !attempt.Cancelled && !Expired(attempt);
        }
    }

    public void Finish(PendingConsent attempt)
    {
        lock (gate)
        {
            finishing.Remove(attempt);
        }
    }

    // Ends the user's attempts at a provider, so one begun before a disconnect cannot finish after it.
    public void Cancel(Guid userId, string providerId)
    {
        lock (gate)
        {
            foreach (var attempt in open.Values.Concat(finishing).Where(Mine).ToArray())
            {
                attempt.Cancelled = true;
                attempt.Expiry?.Dispose();
                open.Remove(attempt.Attempt.State);
            }
        }
        bool Mine(PendingConsent item) => item.UserId == userId && item.Provider.Id == providerId;
    }

    private bool Expired(PendingConsent attempt) => attempt.ExpiresUtc <= clock.GetUtcNow();

    private void Expire(object? state)
    {
        lock (gate)
        {
            if (state is string key && open.Remove(key, out var expired))
            {
                expired.Expiry?.Dispose();
            }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            foreach (var attempt in open.Values)
            {
                attempt.Expiry?.Dispose();
            }
            open.Clear();
        }
    }
}
