using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.StartActivity;

internal sealed class StartActivityCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    ICurrentUser user,
    IUserKeys keys,
    IHttpContextAccessor http,
    TimeProvider clock
) : IRequestHandler<StartActivityCommand, Guid>
{
    public async Task<Guid> Handle(StartActivityCommand command, CancellationToken ct)
    {
        // Only MCP calls and automatic mail sorting open an interaction before dispatch.
        if (command.Source is not ("mcp" or "mail"))
        {
            throw new ApiErrorException("invalid_activity_source");
        }
        var key = await keys.Get(user.UserId, ct);
        // Commit separately before dispatch. A lost connection or process failure leaves a visible start.
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = user.UserId;
        var entry = new ActivityEntry
        {
            Id = Guid.NewGuid(),
            UserId = db.UserScope,
            Source = command.Source,
            Agent = command.Source == "mcp" ? user.Agent : null,
            Action = command.Action,
            Status = "started",
            Target = command.Target,
            Detail = command.Detail,
            Outcome = "",
            StartedUtc = clock.GetUtcNow(),
        };
        key.Seal(entry);
        db.Activity.Add(entry);
        await db.SaveChangesAsync(ct);
        PendingChanges.Open(http.HttpContext, entry.Id, command.Action);
        return entry.Id;
    }
}
