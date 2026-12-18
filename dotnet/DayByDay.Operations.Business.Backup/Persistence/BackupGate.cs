using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Operations.Business.Backup.Persistence;

// The single host must not replace an activity while a provider call is in flight.
// The scheduler is serialized separately by the Automation transaction lock.
public sealed class BackupGate
{
    private readonly Lock sync = new();
    private int requests;
    private bool busy;
    private bool restoring;

    public IDisposable EnterRequest()
    {
        lock (sync)
        {
            if (restoring)
            {
                throw new ApiErrorException("backup_busy", 503);
            }
            requests++;
            return new Lease(() =>
            {
                lock (sync)
                {
                    requests--;
                }
            });
        }
    }

    internal IDisposable BeginBackup(bool restore = false)
    {
        lock (sync)
        {
            if (busy || (restore && requests > 0))
            {
                throw new ApiErrorException("backup_busy", 409);
            }
            busy = true;
            restoring = restore;
            return new Lease(() =>
            {
                lock (sync)
                {
                    restoring = false;
                    busy = false;
                }
            });
        }
    }

    private sealed class Lease(Action release) : IDisposable
    {
        private Action? pending = release;

        public void Dispose() => Interlocked.Exchange(ref pending, null)?.Invoke();
    }
}
