using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;

internal sealed class RecordChangesCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<RecordChangesCommand>
{
    public async Task Handle(RecordChangesCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = user.UserId;
        await ChangeEntries.Add(db, command.Change, ChangeEntries.Origin.Web, clock.GetUtcNow(), ct);
    }
}
