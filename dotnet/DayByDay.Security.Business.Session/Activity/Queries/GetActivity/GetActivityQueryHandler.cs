using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetActivity;

internal sealed class GetActivityQueryHandler(SecurityDbContext db)
    : IRequestHandler<GetActivityQuery, ActivityPageDto>
{
    public async Task<ActivityPageDto> Handle(GetActivityQuery query, CancellationToken ct)
    {
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        Validate(query, search);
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
        if (search != null)
        {
            // Match the same fields the log shows, ignoring case and treating wildcards literally.
            const string collation = "pg_unicode_fast";
            var pattern = LiteralPattern(search);
            rows = rows.Where(row =>
                EF.Functions.ILike(EF.Functions.Collate(row.Action, collation), pattern, "!")
                || EF.Functions.ILike(EF.Functions.Collate(row.Detail, collation), pattern, "!")
                || EF.Functions.ILike(EF.Functions.Collate(row.Outcome, collation), pattern, "!")
                || EF.Functions.ILike(EF.Functions.Collate(row.Target, collation), pattern, "!")
                || (
                    row.Agent != null
                    && EF.Functions.ILike(EF.Functions.Collate(row.Agent, collation), pattern, "!")
                )
                || EF.Functions.ILike(row.Id.ToString(), pattern, "!")
                || (
                    row.InteractionId != null
                    && EF.Functions.ILike(row.InteractionId.Value.ToString(), pattern, "!")
                )
            );
        }
        var total = await rows.CountAsync(ct);
        var expand = query.IncludeChanges && query.InteractionId.HasValue;
        var items =
            total <= query.Offset
                ? []
                : await rows.OrderByDescending(row => row.StartedUtc)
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
                        ReadChanges(expand && row.Id == query.InteractionId ? row.ChangesJson : null),
                        row.Agent
                    ))
                    .ToArrayAsync(ct);
        return new(items, query.Offset + items.Length < total, total);
    }

    private static void Validate(GetActivityQuery query, string? search)
    {
        void Require(bool valid, string field, string reason)
        {
            if (!valid)
            {
                throw ApiErrorException.Rejected("invalid_activity_filter", field, reason);
            }
        }
        Require(query.Offset >= 0, "offset", "Use 0 or more.");
        Require(query.Limit is >= 1 and <= 100, "limit", "Use 1 to 100.");
        Require(query.Source is null or "mcp" or "web" or "mail", "source", "Use mcp, web or mail.");
        Require(
            query.Status is null or "started" or "succeeded" or "failed" or "cancelled",
            "status",
            "Use started, succeeded, failed or cancelled."
        );
        Require(
            query.Action == null || query.Action is { Length: > 0 and <= 64 } && !query.Action.Contains('\0'),
            "action",
            "Use an exact tool name."
        );
        Require(query.InteractionId != Guid.Empty, "interactionId", "Use the ID of a logged call.");
        Require(
            query.Target == null
                || query.Target is { Length: > 0 and <= 2048 } && !query.Target.Any(char.IsControl),
            "target",
            "Use 1 to 2048 characters on one line."
        );
        Require(
            search == null || search.Length <= 100 && !search.Any(char.IsControl),
            "search",
            "Use at most 100 characters on one line."
        );
    }

    private static string LiteralPattern(string search) =>
        "%" + search.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";

    private static ActivityChangeDto[]? ReadChanges(string? json) =>
        json == null
            ? null
            : ActivityChanges
                .Decode(json)
                .Select(field => new ActivityChangeDto(field.Field, field.Before, field.After))
                .ToArray();
}
