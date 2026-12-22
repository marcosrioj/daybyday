using DayByDay.Security.Common.Persistence.Activity;

namespace DayByDay.Security.Business.Session.Activity;

// MCP transport and tool services can have separate DI scopes in one HTTP request.
internal sealed class PendingChanges(Guid id, string action)
{
    private int changes;

    public Guid Id { get; } = id;
    public string? Json { get; private set; }

    // A tool that changes one record keeps its comparison. A batch keeps how many changes it made, because the comparison
    // of the last record would pass for all of them.
    public void Add(string changed, int targets, string json)
    {
        changes += targets;
        Json =
            changed == action || changes == 1
                ? json
                : ActivityChanges.Encode([new("Batch", null, $"{changes} changes")]);
    }
}
