using DayByDay.Security.Common.Persistence.Activity;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Security.Business.Session.Activity;

// The changes made while an MCP call or mail sorting has an entry open. MCP transport and tool services can have separate
// DI scopes in one HTTP request.
internal sealed class PendingChanges(Guid id, string action)
{
    // Tools over many records. Each record gets an entry of its own, even when the batch has only one.
    private static readonly string[] Batches = ["tasks_batch_", "events_batch_", "questions_batch_"];

    private readonly List<RecordedChange> changes = [];

    public static void Open(HttpContext? request, Guid id, string action)
    {
        if (request != null)
        {
            request.Items[typeof(PendingChanges)] = new PendingChanges(id, action);
        }
    }

    public static PendingChanges? Of(HttpContext? request) =>
        request?.Items[typeof(PendingChanges)] as PendingChanges;

    // The changes of this entry, or null when it has none open. A change after this is not part of the call.
    public static PendingChanges? Close(HttpContext? request, Guid id)
    {
        var pending = Of(request);
        return pending?.Id == id && request!.Items.Remove(typeof(PendingChanges)) ? pending : null;
    }

    private Guid Id { get; } = id;

    public void Add(RecordedChange change) => changes.Add(change);

    // A task_update that only completes or reopens its task is saved as a completion.
    private bool IsAbout(RecordedChange change) =>
        change.Targets.Length == 1
        && (change.Action == action || (action, change.Action) is ("task_update", "task_completion"));

    // What the entry of the call says and what is saved beside it. The entry takes the record and the comparison of the
    // change the call is about, or counts the changes of a batch. Any other change has an entry of its own, because the
    // activity of a record is found by the record. A call that failed keeps none: what it saved before that still counts.
    public (string? Target, string? ChangesJson, RecordedChange[] Others) Settle(bool succeeded)
    {
        if (!succeeded || changes.Count == 0)
        {
            return (null, null, [.. changes]);
        }
        var own = changes.Find(IsAbout)
            ?? (
                changes is [{ Targets.Length: 1 }]
                && !Array.Exists(Batches, name => action.StartsWith(name, StringComparison.Ordinal))
                    ? changes[0]
                    : null
            );
        if (own != null)
        {
            return (own.Targets[0], own.ChangesJson, [.. changes.Where(change => change != own)]);
        }
        var count = changes.Sum(change => change.Targets.Length);
        var summary = new ActivityField("Batch", null, $"{count} change{(count == 1 ? "" : "s")}");
        return (null, ActivityChanges.Encode([summary]), [.. changes]);
    }
}
