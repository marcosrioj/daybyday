using System.Data.Common;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;
using DayByDay.Security.Common.Persistence.Activity;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Service;

internal sealed class ChangeLog(ISender sender, IHttpContextAccessor http) : IChangeLog
{
    public Task Record(string action, string target, params FieldChange[] changes) =>
        RecordMany(action, [target], changes);

    public async Task RecordMany(string action, IEnumerable<string> targets, params FieldChange[] changes)
    {
        using var activity = FeatureTelemetry.Start("Activity.RecordChanges");
        var fields = changes
            .Where(change => change.Before != change.After)
            .Select(change => new ActivityField(change.Field, Protect(change.Before), Protect(change.After)))
            .ToArray();
        // A creation has no earlier text to compare. The entry says that the record is new and links it, without copying
        // its contents into local history.
        if (
            fields.Length == 0
            && action is "task_create" or "event_create" or "question_create" or "task_list_create"
        )
        {
            fields = [new("Record", null, "Created")];
        }
        if (fields.Length == 0)
        {
            return;
        }

        var change = new RecordedChange(
            action,
            targets.Select(SafeTarget).ToArray(),
            fields.Length,
            ActivityChanges.Encode(fields)
        );
        if (change.Targets.Length == 0)
        {
            return;
        }
        var context = http.HttpContext;
        if (context?.Items[typeof(PendingChanges)] is PendingChanges pending)
        {
            // Finish the MCP interaction and save its changes in the same transaction.
            pending.Add(change);
            return;
        }

        // The command has committed. A disconnected client must not cancel the log write.
        using var deadline = new CancellationTokenSource(Deadline(change.Targets.Length));
        try
        {
            await sender.Send(new RecordChangesCommand(change), deadline.Token);
        }
        catch (Exception error)
            when (context != null
                && !context.Response.HasStarted
                && error
                    is DbException
                        or DbUpdateException
                        or TimeoutException
                        or OperationCanceledException
                        or IOException
            )
        {
            // The item already changed. Preserve the receipt so clients do not retry the mutation.
            context.Response.Headers["DayByDay-Activity"] = "unconfirmed";
        }
    }

    // A shared tag change writes one entry per linked question. One development machine wrote 33,335 entries in a
    // rename that took 2.3 seconds in all, so a slower disk can pass five seconds on a tag that links a few tens of
    // thousands of questions and leave a partial history. Allow another second for every 5,000 targets, up to
    // two minutes.
    internal static TimeSpan Deadline(int targets) =>
        TimeSpan.FromSeconds(Math.Min(120, 5 + (double)targets / 5_000));

    private static string SafeTarget(string target) =>
        target.Length <= 2048 && !target.Any(char.IsControl) && !ActivityDetail.ContainsCredential(target)
            ? target
            : "";

    private static string? Protect(string? value) =>
        value switch
        {
            null => null,
            { Length: > 16_384 } => "[value too long]",
            _ when value.Contains('\0') || ActivityDetail.ContainsCredential(value) => "[redacted]",
            _ => value,
        };
}
