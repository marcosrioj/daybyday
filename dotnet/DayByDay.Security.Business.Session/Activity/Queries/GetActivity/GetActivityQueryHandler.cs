using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetActivity;

internal sealed class GetActivityQueryHandler(SecurityDbContext db)
    : IRequestHandler<GetActivityQuery, ActivityDto[]>
{
    public async Task<ActivityDto[]> Handle(GetActivityQuery query, CancellationToken ct)
    {
        if (
            query.Offset < 0
            || query.Limit is < 1 or > 100
            || query.Source is not (null or "mcp" or "web" or "api" or "gmail")
            || query.Status is not (null or "started" or "succeeded" or "failed" or "cancelled")
            || query.Action is { Length: 0 or > 64 }
            || query.Action?.Contains('\0') == true
            || query.InteractionId == Guid.Empty
            || query.Target is { Length: 0 or > 2048 }
            || query.Target?.Any(char.IsControl) == true
        )
        {
            throw new ApiErrorException("invalid_activity_filter");
        }
        var rows = db.Activity.AsNoTracking();
        if (query.Target is { } target)
        {
            // Appended details store the interaction UUID as their target. Resolve their parent
            // independently of source and status filters, before paging the matching entries.
            rows = rows.Where(row =>
                row.InteractionId == null
                    ? row.Target == target
                    : db.Activity.Any(parent => parent.Id == row.InteractionId && parent.Target == target)
            );
        }
        if (query.Source != null)
        {
            rows = rows.Where(row => row.Source == query.Source);
        }
        if (query.Status != null)
        {
            rows = rows.Where(row => row.Status == query.Status);
        }
        if (query.Action != null)
        {
            rows = rows.Where(row => row.Action == query.Action);
        }
        if (query.InteractionId is Guid id)
        {
            rows = rows.Where(row => row.Id == id || row.InteractionId == id);
        }
        if (query.ChangesOnly)
        {
            rows = rows.Where(row => row.ChangesJson != null);
        }
        var expand = query.IncludeChanges && query.InteractionId.HasValue;
        return await rows.OrderByDescending(row => row.StartedUtc)
            .ThenByDescending(row => row.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(row => new ActivityDto(
                row.Id,
                row.InteractionId,
                row.Source,
                row.Action,
                row.Status,
                row.Target,
                row.Detail,
                row.Outcome,
                row.StartedUtc,
                row.FinishedUtc,
                row.ChangesJson != null,
                ReadChanges(expand && row.Id == query.InteractionId ? row.ChangesJson : null)
            ))
            .ToArrayAsync(ct);
    }

    private static ActivityChangeDto[]? ReadChanges(string? json) =>
        json == null
            ? null
            : ActivityChanges
                .Decode(json)
                .Select(field => new ActivityChangeDto(field.Field, field.Before, field.After))
                .ToArray();
}
