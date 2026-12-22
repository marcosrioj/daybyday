namespace DayByDay.Security.Common.Domain;

// What one area of the object store holds. Unreferenced counts stored files that nothing names.
public sealed record StorageAreaReport(string Name, int Objects, long Bytes, int Unreferenced);

// A module that keeps files in the object store describes them to the Admin page and can tidy them. The operation is an
// explicit admin action, never background work.
public interface IStorageArea
{
    string Name { get; }

    Task<StorageAreaReport> Report(CancellationToken ct);

    // Removes the stored files that nothing names. Returns how many were removed.
    Task<int> Sweep(CancellationToken ct);
}
