namespace DayByDay.Security.Common.Domain;

// Work that reads or writes one user's records holds a lease for that user: a request, a sync run, a mailbox window.
// A restore of that user, a new encryption key or the removal of their account waits for those leases to end and refuses
// new ones until it finishes. Nobody else's work is held back, so one user's restore never pauses another user.
public interface IUserWork
{
    // Throws backup_busy (503) while that user is being restored.
    IUserLease Enter(Guid user);

    // Stops that user's work and waits for it to end, as a restore does, and refuses their new work until the returned
    // hold is disposed. Removing an account uses it so that no run in flight writes rows after they are erased, and a new
    // encryption key so that none reads or writes with the earlier one. Throws backup_busy (409) when the work does not
    // end in time or the user is already paused.
    Task<IDisposable> Pause(Guid user, CancellationToken ct);
}

public interface IUserLease : IDisposable
{
    // Cancelled when a restore of this user begins, so long work such as a sync run stops at its next step instead of
    // making the restore wait for it.
    CancellationToken Paused { get; }
}
