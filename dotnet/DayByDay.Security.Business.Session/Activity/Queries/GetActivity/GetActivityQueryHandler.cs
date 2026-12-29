using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetActivity;

internal sealed class GetActivityQueryHandler(SecurityDbContext db, IUserKeys keys)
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
            var (names, ending) = ActivityTarget.Aliases(target);
            // Under another name an entry counts when it changed the record or tried to. Reading a record is not part of
            // what happened to it.
            var about = db.Activity.Where(row =>
                row.Target == target
                || (
                    (row.ChangesJson != null || row.Status != "succeeded")
                    && (names.Contains(row.Target) || (ending != null && row.Target.EndsWith(ending)))
                )
            );
            rows = rows.Where(row => about.Any(entry => entry.Id == (row.InteractionId ?? row.Id)));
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
        var key = await keys.Get(db.UserScope, ct);
        var newest = rows.OrderByDescending(row => row.StartedUtc).ThenByDescending(row => row.Id);
        IQueryable<ActivityEntry> page;
        int total;
        if (search == null)
        {
            total = await rows.CountAsync(ct);
            page = newest.Skip(query.Offset).Take(query.Limit);
        }
        else
        {
            var found = await Find(newest, search, key, ct);
            total = found.Count;
            var ids = found.Skip(query.Offset).Take(query.Limit).ToArray();
            page = newest.Where(row => ids.Contains(row.Id));
        }
        var expand = query.IncludeChanges && query.InteractionId.HasValue;
        var fields = page.Select(row => new
        {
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
            HasChanges = row.ChangesJson != null,
            ChangesJson = expand && row.Id == query.InteractionId ? row.ChangesJson : null,
            row.Agent,
        });
        var entries = total <= query.Offset ? [] : await fields.ToArrayAsync(ct);
        ActivityDto[] items =
        [
            .. entries.Select(row => new ActivityDto(
                row.Id,
                row.InteractionId,
                row.Source,
                row.Action,
                row.Status,
                row.Target,
                key.OpenDetail(row.Id, row.Detail),
                row.Outcome,
                row.StartedUtc,
                row.FinishedUtc,
                row.HasChanges,
                ReadChanges(key.OpenChanges(row.Id, row.ChangesJson)),
                row.Agent
            )),
        ];
        return new(items, query.Offset + items.Length < total, total);
    }

    // The entries with this text in a field that the log shows, in any case and in the order of the rows. The database
    // holds the detail encrypted, so it is opened here, and only when no other field has the text.
    private static async Task<List<Guid>> Find(
        IQueryable<ActivityEntry> rows,
        string search,
        UserKey? key,
        CancellationToken ct
    )
    {
        bool Has(string? text) => text?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
        var texts = rows.Select(row => new
        {
            row.Id,
            row.InteractionId,
            row.Action,
            row.Outcome,
            row.Target,
            row.Agent,
            row.Detail,
        });
        var found = new List<Guid>();
        await foreach (var row in texts.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (
                Has(row.Action)
                || Has(row.Outcome)
                || Has(row.Target)
                || Has(row.Agent)
                || Has(row.Id.ToString())
                || Has(row.InteractionId?.ToString())
                || Has(key.OpenDetail(row.Id, row.Detail))
            )
            {
                found.Add(row.Id);
            }
        }
        return found;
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
        Require(
            query.Source is null or "mcp" or "web" or "mail" or "sms",
            "source",
            "Use mcp, web, mail or sms."
        );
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

    private static ActivityChangeDto[]? ReadChanges(string? json) =>
        json == null
            ? null
            : ActivityChanges
                .Decode(json)
                .Select(field => new ActivityChangeDto(field.Field, field.Before, field.After))
                .ToArray();
}
