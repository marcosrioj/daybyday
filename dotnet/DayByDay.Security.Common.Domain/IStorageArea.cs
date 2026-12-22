namespace DayByDay.Security.Common.Domain;

// What one area of the object store holds. Pending counts files that still live outside the store, for example an
// attachment saved in the database before the store existed. Unreferenced counts stored files that nothing names.
public sealed record StorageAreaReport(
    string Name,
    int Objects,
    long Bytes,
    int Pending,
    long PendingBytes,
    int Unreferenced
);

// A module that keeps files in the object store describes them to the owner's Admin page and can tidy them. The
// operations are explicit owner actions, never background work.
public interface IStorageArea
{
    string Name { get; }

    Task<StorageAreaReport> Report(CancellationToken ct);

    // Moves the pending files into the store, checking each one by reading it back. Returns how many moved.
    Task<int> Move(CancellationToken ct);

    // Removes the stored files that nothing names. Returns how many were removed.
    Task<int> Sweep(CancellationToken ct);
}
