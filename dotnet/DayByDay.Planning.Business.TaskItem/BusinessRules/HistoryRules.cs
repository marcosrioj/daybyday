using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Which records a request for history or for an undo means.
internal static class HistoryRules
{
    // The history of questions belongs to the knowledge module, which answers through IQuestionHistorySource.
    public const string Question = "question";

    public static IQuestionHistorySource Questions(IQuestionHistorySource? source) =>
        source ?? throw TaskFilter.Invalid("kind", "Use task or event.");

    public static string Kind(string? kind) =>
        kind is "task" or "event" ? kind : throw TaskFilter.Invalid("kind", "Use task, event or question.");

    // An occurrence has no history of its own, so its ID means its series.
    public static Guid Record(string id) =>
        Guid.TryParseExact(id, "N", out var compact) ? compact
        : EventRules.TryOccurrence(id, out var series, out _, out _) ? series
        : Guid.TryParse(id, out var guid) ? guid
        : throw TaskFilter.Invalid("recordId", "Use the ID of a task, an event or an occurrence.");

    public static Guid? Operation(string? operation) =>
        string.IsNullOrEmpty(operation) ? null
        : Guid.TryParse(operation, out var id) ? id
        : throw TaskFilter.Invalid("operation", "Use an operation ID from the history.");
}
