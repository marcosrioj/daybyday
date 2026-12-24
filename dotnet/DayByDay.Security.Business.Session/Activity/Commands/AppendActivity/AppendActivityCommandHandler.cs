using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Commands.AppendActivity;

internal sealed class AppendActivityCommandHandler(SecurityDbContext db, IUserKeys keys, TimeProvider clock)
    : IRequestHandler<AppendActivityCommand, Guid>
{
    public async Task<Guid> Handle(AppendActivityCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (!ActivityDetail.Valid(request.Detail))
        {
            throw ApiErrorException.Rejected("invalid_detail", "detail", ActivityDetail.Rule);
        }
        var id = request.InteractionId;
        if (
            !await db
                .Activity.AsNoTracking()
                .AnyAsync(
                    row => row.Id == id && row.InteractionId == null && row.Action != "activity_append",
                    ct
                )
        )
        {
            throw new ApiErrorException("interaction_not_found", 404);
        }

        var key = await keys.Get(db.UserScope, ct);
        if (command.McpEntryId is Guid started)
        {
            // The MCP filter already recorded this call. Link that exact row once.
            var call = db.Activity.Where(row =>
                row.Id == started
                && row.Source == "mcp"
                && row.Status == "started"
                && row.Action == "activity_append"
                && row.InteractionId == null
            );
            var detail = await call.Select(row => row.Detail).SingleOrDefaultAsync(ct);
            if (detail == null || key.OpenDetail(started, detail) != request.Detail.Trim())
            {
                throw ApiErrorException.Conflict;
            }
            var changed = await call.ExecuteUpdateAsync(
                setters => setters.SetProperty(row => row.InteractionId, id),
                ct
            );
            return changed == 1 ? started : throw ApiErrorException.Conflict;
        }

        var now = clock.GetUtcNow();
        var entry = new ActivityEntry
        {
            Id = Guid.NewGuid(),
            UserId = db.UserScope,
            InteractionId = id,
            Source = "web",
            Action = "activity_append",
            Status = "succeeded",
            Target = id.ToString(),
            Detail = request.Detail.Trim(),
            Outcome = "Detail added.",
            StartedUtc = now,
            FinishedUtc = now,
        };
        key.Seal(entry);
        db.Activity.Add(entry);
        await db.SaveChangesAsync(ct);
        return entry.Id;
    }
}
