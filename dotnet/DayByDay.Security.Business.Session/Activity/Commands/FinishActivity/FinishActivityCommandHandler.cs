using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.FinishActivity;

internal sealed class FinishActivityCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<FinishActivityCommand, bool>
{
    public async Task<bool> Handle(FinishActivityCommand command, CancellationToken ct)
    {
        if (command.Status is not ("succeeded" or "failed" or "cancelled"))
        {
            throw new ApiErrorException("invalid_activity_status");
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = user.UserId;
        var now = clock.GetUtcNow();
        // The call and what it changed are saved together, so an entry that says succeeded is never without them.
        await using var transaction =
            command.Others.Length == 0 ? null : await db.Database.BeginTransactionAsync(ct);
        var changed = await db
            .Activity.Where(row => row.Id == command.Id && row.Status == "started")
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(row => row.Status, command.Status)
                        .SetProperty(row => row.Target, command.Target)
                        .SetProperty(row => row.Outcome, command.Outcome)
                        .SetProperty(row => row.ChangesJson, command.ChangesJson)
                        .SetProperty(row => row.FinishedUtc, now),
                ct
            );
        if (changed != 1)
        {
            throw ApiErrorException.Conflict;
        }
        if (transaction != null)
        {
            var origin = await db
                .Activity.Where(row => row.Id == command.Id)
                .Select(row => new ChangeEntries.Origin(row.Source, row.Agent, row.Detail))
                .SingleAsync(ct);
            foreach (var change in command.Others)
            {
                await ChangeEntries.Add(db, change, origin, now, ct);
            }
            await transaction.CommitAsync(ct);
        }
        return true;
    }
}
