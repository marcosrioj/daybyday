namespace DayByDay.Planning.Business.TaskItem;

// A provider calls this address when a watched calendar changes. It reaches the app only through the private
// connector, and the service checks the channel and its secret token.
public static class SyncPush
{
    public const string Path = "/api/planning/sync/notify";
}
