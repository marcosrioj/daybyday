using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Service;

internal sealed class ChangeLog(ISender sender) : IChangeLog
{
    public async Task Record(string action, string target, params FieldChange[] changes)
    {
        using var activity = FeatureTelemetry.Start("Activity.RecordChange");
        await sender.Send(new RecordChangesCommand(action, [target], changes));
    }

    // One change that touched several records, such as a tag of many questions.
    public async Task RecordMany(string action, IEnumerable<string> targets, params FieldChange[] changes)
    {
        using var activity = FeatureTelemetry.Start("Activity.RecordChanges");
        await sender.Send(new RecordChangesCommand(action, [.. targets], changes));
    }
}
