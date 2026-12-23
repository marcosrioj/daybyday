using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.Persistence;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// How the sync reads a failure of a provider and the state of a record.
internal static class SyncRules
{
    public const string NotConnected = "No account is connected, so nothing was read.";

    // A list delete that the user chose to send although the provider still holds tasks in the list.
    public const string ForceDelete = "force_delete";

    // The provider still holds tasks in a list that was deleted here, so the list was not deleted there.
    public const string ListNotEmpty = "remote_list_not_empty";

    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LastRetry = TimeSpan.FromHours(6);

    // 30 seconds, then doubling, never more than six hours.
    public static TimeSpan Backoff(int attempts) =>
        TimeSpan.FromTicks(
            Math.Min(LastRetry.Ticks, FirstRetry.Ticks * (1L << Math.Clamp(attempts - 1, 0, 20)))
        );

    // The provider will answer the same again, so the user has to choose what to do with the record.
    public static bool Settles(ApiErrorException error) =>
        error.Status == 409
        || error.Message
            is "invalid_task"
                or "task_read_only"
                or "provider_denied"
                or "event_read_only"
                or "invalid_calendar_event"
                or "task_missing"
                or "calendar_event_missing";

    // The account has to be connected again, so nothing more can be sent in this run.
    public static bool Disconnected(ApiErrorException error) =>
        error.Message is "provider_disconnected" or "provider_reconnect";

    // A record that waits to be pulled takes the remote copy like a synced one. One with an edit that was never pushed
    // keeps it, and is compared by its etag instead.
    public static bool TakesRemote(string state) => state is SyncStates.Synced or SyncStates.PendingPull;

    public static bool Unpushed(string state) => state is SyncStates.PendingPush or SyncStates.Conflict;

    // A record that no provider holds yet and that waits to be created at one.
    public static bool Creatable(string state) => state is SyncStates.LocalOnly or SyncStates.PendingPush;

    // The database keeps only the hash of the secret that a provider sends with a notification.
    public static string TokenHash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
