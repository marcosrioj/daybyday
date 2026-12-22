namespace DayByDay.Security.Business.Session.Activity;

// The record that an entry is about. A task is written as "list=<list> task=<id>", an event as "primary event=<id>".
internal static class ActivityTarget
{
    private const string Event = "primary event=";

    // The other names under which entries of this record are kept, and how the target of such an entry can end.
    // The list is only where a task was at the time, so it does not decide whose entry it is. An occurrence also has what
    // changed its whole series. Its ID is the ID of the series, an underscore and its date.
    public static (string[] Names, string? Ending) Aliases(string target)
    {
        if (target.StartsWith("list=", StringComparison.Ordinal))
        {
            var start = target.LastIndexOf(" task=", StringComparison.Ordinal);
            return start < 0 || target.EndsWith('=')
                ? ([], null)
                : ([target[(start + 1)..]], target[start..]);
        }
        if (!target.StartsWith(Event, StringComparison.Ordinal) || target.Length == Event.Length)
        {
            return ([], null);
        }
        var id = target[Event.Length..];
        var series = id.Split('_')[0];
        return Guid.TryParseExact(series, "N", out var key)
            ? ([$"event={id}", $"event={series}", $"event={key:D}", Event + series], null)
            : ([$"event={id}"], null);
    }
}
