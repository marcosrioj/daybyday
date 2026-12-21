using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Planning.Business.Overview.BusinessRules;

// The kinds of record the overview tools cover. The caller passes the ones its key may read.
internal static class OverviewTypes
{
    public const string Tasks = "tasks";
    public const string Events = "events";
    public const string Questions = "questions";
    public const string Mail = "mail";
    public const string Activity = "activity";

    public static readonly string[] Searchable = [Tasks, Events, Questions, Mail];

    // Types named by the caller, or every allowed one when none is named. Skipped lists the requested ones the
    // caller may not read. An unknown name is an error.
    public static (string[] Use, string[] Skipped) Resolve(
        string[]? requested,
        string[] allowed,
        string[] known
    )
    {
        if (requested is not { Length: > 0 })
        {
            return (known.Where(allowed.Contains).ToArray(), []);
        }
        var names = requested.Select(name => name.Trim().ToLowerInvariant()).Distinct().ToArray();
        if (names.FirstOrDefault(name => !known.Contains(name)) is { } unknown)
        {
            throw Invalid("types", $"Unknown type. Use {string.Join(", ", known)}.");
        }
        return (
            names.Where(allowed.Contains).ToArray(),
            names.Where(name => !allowed.Contains(name)).ToArray()
        );
    }

    public static ApiErrorException Invalid(string field, string reason) =>
        new("invalid_filter")
        {
            Details = new Dictionary<string, object?> { ["field"] = field, ["reason"] = reason },
        };

    // A provider that is disconnected or refuses the request leaves its section out. Anything else is a failure.
    public static bool Unavailable(ApiErrorException error) =>
        error.Message.StartsWith("gmail_", StringComparison.Ordinal) && error.Message != "gmail_missing"
        || error.Message is "google_reconnect" or "google_tasks_disconnected";
}
