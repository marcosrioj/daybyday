using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.FinishActivity;

internal sealed class FinishActivityCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user,
    IUserKeys keys,
    IHttpContextAccessor http,
    TimeProvider clock
) : IRequestHandler<FinishActivityCommand, bool>
{
    public async Task<bool> Handle(FinishActivityCommand command, CancellationToken ct)
    {
        if (command.Status is not ("succeeded" or "failed" or "cancelled"))
        {
            throw new ApiErrorException("invalid_activity_status");
        }
        var pending = PendingChanges.Close(http.HttpContext, command.Id);
        var (own, changes, others) = pending?.Settle(command.Status == "succeeded") ?? (null, null, []);
        var target = string.IsNullOrEmpty(own) ? command.Target : own;
        // A call that changed nothing has no text to encrypt.
        var key = changes == null && others.Length == 0 ? null : await keys.Get(user.UserId, ct);
        var stored = key.SealChanges(command.Id, changes);
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = user.UserId;
        var now = clock.GetUtcNow();
        // The call and what it changed are saved together, so an entry that says succeeded is never without them.
        await using var transaction = others.Length == 0 ? null : await db.Database.BeginTransactionAsync(ct);
        var changed = await db
            .Activity.Where(row => row.Id == command.Id && row.Status == "started")
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(row => row.Status, command.Status)
                        .SetProperty(row => row.Target, target)
                        .SetProperty(row => row.Outcome, command.Outcome)
                        .SetProperty(row => row.ChangesJson, stored)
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
            origin = origin with { Detail = key.OpenDetail(command.Id, origin.Detail) };
            foreach (var change in others)
            {
                await ChangeEntries.Add(db, key, change, origin, now, ct);
            }
            await transaction.CommitAsync(ct);
        }
        return true;
    }
}
