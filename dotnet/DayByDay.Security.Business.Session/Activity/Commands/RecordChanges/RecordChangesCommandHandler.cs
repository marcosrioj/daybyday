using System.Data.Common;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;

// The change itself is already saved, so nothing here may make the caller repeat it.
internal sealed class RecordChangesCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user,
    IUserKeys keys,
    IHttpContextAccessor http,
    TimeProvider clock
) : IRequestHandler<RecordChangesCommand>
{
    public async Task Handle(RecordChangesCommand command, CancellationToken ct)
    {
        var fields = Fields(command);
        if (fields.Length == 0 || command.Targets.Length == 0)
        {
            return;
        }
        var change = new RecordedChange(
            command.Action,
            [.. command.Targets.Select(SafeTarget)],
            fields.Length,
            ActivityChanges.Encode(fields)
        );
        var request = http.HttpContext;
        if (PendingChanges.Of(request) is { } pending)
        {
            // Finish the MCP interaction and save its changes in the same transaction.
            pending.Add(change);
            return;
        }

        // The command has committed. A disconnected client must not cancel the log write.
        using var deadline = new CancellationTokenSource(Deadline(change.Targets.Length));
        try
        {
            var key = await keys.Get(user.UserId, deadline.Token);
            await using var db = await factory.CreateDbContextAsync(deadline.Token);
            db.UserScope = user.UserId;
            await ChangeEntries.Add(
                db,
                key,
                change,
                ChangeEntries.Origin.Of(user),
                clock.GetUtcNow(),
                deadline.Token
            );
        }
        catch (Exception error)
            when (request != null
                && !request.Response.HasStarted
                && error
                    is DbException
                        or DbUpdateException
                        or TimeoutException
                        or OperationCanceledException
                        or IOException
                        or ApiErrorException { Status: StatusCodes.Status503ServiceUnavailable }
            )
        {
            // The item already changed. Preserve the receipt so clients do not retry the mutation.
            request.Response.Headers["DayByDay-Activity"] = "unconfirmed";
        }
    }

    // A creation has no earlier text to compare. The entry says that the record is new and links it, without copying its
    // contents into local history.
    private static ActivityField[] Fields(RecordChangesCommand command)
    {
        ActivityField[] fields =
        [
            .. command
                .Changes.Where(change => change.Before != change.After)
                .Select(change => new ActivityField(
                    change.Field,
                    Protect(change.Before),
                    Protect(change.After)
                )),
        ];
        return
            fields.Length == 0
            && command.Action is "task_create" or "event_create" or "question_create" or "task_list_create"
            ? [new("Record", null, "Created")]
            : fields;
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
