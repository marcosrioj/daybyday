using System.Collections.Concurrent;

namespace DayByDay.Planning.Business.TaskItem.Sync;

// One run of one user's sync at a time. The worker and **Sync now** can ask at the same moment, and two runs of the
// same user would push the same record twice. Users do not wait for each other.
internal sealed class SyncRuns
{
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> locks = new();

    // A lease on this user's run, or null when one is already running.
    public IDisposable? TryEnter(Guid user)
    {
        var gate = locks.GetOrAdd(user, _ => new SemaphoreSlim(1, 1));
        return gate.Wait(0) ? new Lease(gate) : null;
    }

    private sealed class Lease(SemaphoreSlim gate) : IDisposable
    {
        private SemaphoreSlim? held = gate;

        public void Dispose() => Interlocked.Exchange(ref held, null)?.Release();
    }
}
