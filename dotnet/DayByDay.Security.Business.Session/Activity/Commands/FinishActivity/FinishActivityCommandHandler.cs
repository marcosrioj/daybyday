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
        return changed == 1 ? true : throw ApiErrorException.Conflict;
    }
}
