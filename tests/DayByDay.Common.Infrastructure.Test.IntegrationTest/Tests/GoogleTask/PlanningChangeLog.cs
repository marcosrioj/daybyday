using DayByDay.Common.Infrastructure.Telemetry;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;

internal sealed class PlanningChangeLog : IChangeLog
{
    public List<(string Action, string Target, FieldChange[] Changes)> Entries { get; } = [];

    public Task Record(string action, string target, params FieldChange[] changes)
    {
        Entries.Add((action, target, changes.Where(change => change.Before != change.After).ToArray()));
        return Task.CompletedTask;
    }
}
