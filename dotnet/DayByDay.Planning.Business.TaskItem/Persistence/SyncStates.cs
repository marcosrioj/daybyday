namespace DayByDay.Planning.Business.TaskItem.Persistence;

// How a record relates to Google. A record with no Google counterpart is local_only and fully valid.
internal static class SyncStates
{
    public const string Synced = "synced";
    public const string PendingPush = "pending_push";
    public const string PendingPull = "pending_pull";
    public const string Conflict = "conflict";
    public const string LocalOnly = "local_only";

    // A local edit of a record that Google already holds waits to be pushed.
    public static string AfterLocalEdit(string? googleId, string current) =>
        googleId == null ? LocalOnly
        : current == Conflict ? Conflict
        : PendingPush;
}
