namespace DayByDay.Planning.Business.TaskItem.Persistence;

// How a record relates to the provider it is linked to. A record with no counterpart is local_only and fully valid.
internal static class SyncStates
{
    public const string Synced = "synced";
    public const string PendingPush = "pending_push";
    public const string PendingPull = "pending_pull";
    public const string Conflict = "conflict";
    public const string LocalOnly = "local_only";

    // A local edit of a record that a provider already holds waits to be pushed. A record without a link waits to be
    // created. One in conflict stays in conflict until the user chooses. The link of a task or an event is its etag,
    // because their external ID can also name where they came from. The link of a list is its external ID.
    public static string AfterLocalEdit(string? link, string current) =>
        current == Conflict ? Conflict
        : link == null ? LocalOnly
        : PendingPush;
}
