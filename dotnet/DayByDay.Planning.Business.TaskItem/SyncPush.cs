namespace DayByDay.Planning.Business.TaskItem;

// Google Calendar calls this address when the watched calendar changes. It reaches the app only through the private
// connector, and the service checks the channel and its secret token.
public static class SyncPush
{
    public const string Path = "/api/planning/sync/notify";
}
