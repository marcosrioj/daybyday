using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Operations.Business.Backup.Persistence;

// A restore replaces one user's rows, so it must not run beside that user's work and no request of that user may cross
// the swap. The gate keeps one count of open work per user. A restore marks its user, cancels that user's long work,
// waits for the rest to end and then blocks that user's new work until it finishes. Other users are never touched.
// A backup or an upload only needs to be the only one for its user.
public sealed class BackupGate(TimeSpan? restoreWait = null) : IUserWork
{
    // How long a restore waits for the user's open work before it gives up with backup_busy (409).
    public static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(20);

    private readonly TimeSpan wait = restoreWait ?? DefaultWait;
    private readonly Lock sync = new();
    private readonly Dictionary<Guid, State> users = [];

    private sealed class State
    {
        public int Open;
        public bool Busy;
        public bool Restoring;
        public CancellationTokenSource Pause = new();
        public TaskCompletionSource? Drained;
    }

    private State Of(Guid user)
    {
        if (!users.TryGetValue(user, out var state))
        {
            users[user] = state = new State();
        }
        return state;
    }

    public IDisposable EnterRequest(Guid user) => Enter(user);

    public IUserLease Enter(Guid user)
    {
        lock (sync)
        {
            var state = Of(user);
            if (state.Restoring)
            {
                throw new ApiErrorException("backup_busy", 503);
            }
            state.Open++;
            return new Lease(this, state, state.Pause.Token);
        }
    }

    // Only one backup, upload or restore at a time for a user.
    internal IDisposable BeginBackup(Guid user)
    {
        lock (sync)
        {
            var state = Of(user);
            if (state.Busy || state.Restoring)
            {
                throw new ApiErrorException("backup_busy", 409);
            }
            state.Busy = true;
            return new Hold(() =>
            {
                lock (sync)
                {
                    state.Busy = false;
                }
            });
        }
    }

    public Task<IDisposable> Pause(Guid user, CancellationToken ct) => BeginRestore(user, ct);

    // Blocks the user's new work, cancels the user's long work and waits for the open work to end. A user whose work
    // does not end in time keeps it, and the restore is refused with backup_busy (409).
    internal async Task<IDisposable> BeginRestore(Guid user, CancellationToken ct)
    {
        State state;
        CancellationTokenSource pause;
        Task drained;
        lock (sync)
        {
            state = Of(user);
            if (state.Busy || state.Restoring)
            {
                throw new ApiErrorException("backup_busy", 409);
            }
            state.Busy = true;
            state.Restoring = true;
            pause = state.Pause;
            state.Drained = state.Open == 0 ? null : new(TaskCreationOptions.RunContinuationsAsynchronously);
            drained = state.Drained?.Task ?? Task.CompletedTask;
        }
        try
        {
            await pause.CancelAsync();
            await drained.WaitAsync(wait, ct);
        }
        catch (Exception error)
        {
            End(state);
            if (error is OperationCanceledException && ct.IsCancellationRequested)
            {
                throw;
            }
            throw new ApiErrorException("backup_busy", 409);
        }
        return new Hold(() => End(state));
    }

    private void End(State state)
    {
        lock (sync)
        {
            state.Restoring = false;
            state.Busy = false;
            state.Drained = null;
            // Work that starts after a restore gets a fresh token, because the old one was cancelled.
            state.Pause = new CancellationTokenSource();
        }
    }

    private void Leave(State state)
    {
        lock (sync)
        {
            if (--state.Open == 0)
            {
                state.Drained?.TrySetResult();
            }
        }
    }

    private sealed class Lease(BackupGate gate, State state, CancellationToken paused) : IUserLease
    {
        private State? held = state;

        public CancellationToken Paused { get; } = paused;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref held, null) is { } open)
            {
                gate.Leave(open);
            }
        }
    }

    private sealed class Hold(Action release) : IDisposable
    {
        private Action? pending = release;

        public void Dispose() => Interlocked.Exchange(ref pending, null)?.Invoke();
    }
}
