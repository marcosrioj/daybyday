using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.PushEvents;

// Creates the new events at a provider and then sends the edits and deletions of the events it holds.
internal sealed class PushEventsCommandHandler(
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock,
    SyncOptions options
) : IRequestHandler<PushEventsCommand, SyncStepResult>
{
    private Guid UserId => user.UserId;

    public Task<SyncStepResult> Handle(PushEventsCommand command, CancellationToken ct)
    {
        var provider = command.Provider;
        var push = new ProviderPush(factory, UserId, provider, clock.GetUtcNow());
        return push.Run(
            () => command.New ? Create(provider, push, ct) : Task.CompletedTask,
            () => Update(provider, push, ct)
        );
    }

    private async Task Create(IPlanningProvider provider, ProviderPush push, CancellationToken ct)
    {
        await using var list = await factory.CreateDbContextAsync(ct);
        // A series before its exceptions, so an exception finds the external ID of its series.
        var ids = await list
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.ExternalEtag == null
                && row.DeletedUtc == null
                && !row.ReadOnly
                && (row.SyncState == SyncStates.LocalOnly || row.SyncState == SyncStates.PendingPush)
            )
            .OrderBy(row => row.SeriesId != null)
            .ThenBy(row => row.CreatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db
                .Events.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { ExternalEtag: null, DeletedUtc: null } || !SyncRules.Creatable(row.SyncState))
            {
                continue;
            }
            if (!(await push.Gate(db, SyncQueues.Event, id, ct)).Due)
            {
                continue;
            }
            if (row.SeriesId == null)
            {
                await CreateEvent(provider, push, row, ct);
                continue;
            }
            var series = await db
                .Events.Where(item =>
                    item.Id == row.SeriesId && item.Provider == provider.Id && item.ExternalEtag != null
                )
                .Select(item => item.ExternalId)
                .FirstOrDefaultAsync(ct);
            if (series != null)
            {
                await CreateException(provider, push, row, series, ct);
            }
        }
    }

    // The event carries an ID of its own, so a retry after a lost answer finds it instead of making a second one. An event
    // that was deleted there and then undone here had a copy, which comes back when the provider still keeps it.
    private static async Task CreateEvent(
        IPlanningProvider provider,
        ProviderPush push,
        EventEntry row,
        CancellationToken ct
    )
    {
        var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
        if (row is { ExternalId: { } copy, LastSyncedUtc: not null } && row.Provider == provider.Id)
        {
            string? etag;
            try
            {
                etag = await provider.RestoreEvent(new(copy, Fields(row, text, copy, ""), Repeat(row)), ct);
            }
            catch (ApiErrorException error) when (!SyncRules.Disconnected(error))
            {
                await push.Refused(SyncQueues.Event, row.Id, error, ct);
                return;
            }
            if (etag != null)
            {
                await push.Link(SyncQueues.Event, row.Id, row.Version, copy, etag, truncated, ct);
                return;
            }
        }
        string? rule = null;
        if (row.RecurrenceRule != null)
        {
            rule = RecurrenceRule.TryParse(row.RecurrenceRule)?.ToRrule();
            if (rule == null)
            {
                await push.Refused(SyncQueues.Event, row.Id, new("invalid_calendar_event"), ct);
                return;
            }
        }
        Created created;
        try
        {
            created = await provider.CreateEvent(new(Draft(row, text), rule), ct);
        }
        catch (ApiErrorException error) when (!SyncRules.Disconnected(error))
        {
            await push.Refused(SyncQueues.Event, row.Id, error, ct);
            return;
        }
        await push.Link(
            SyncQueues.Event,
            row.Id,
            row.Version,
            created.ExternalId,
            created.Etag,
            truncated,
            ct
        );
    }

    // An occurrence changed or cancelled here for a series the provider holds. The provider finds it by its original
    // start, and records the exception when the occurrence is edited or deleted. One that was cancelled there comes back
    // when it had a copy before, because then this app cancelled it and an undo followed.
    private static async Task CreateException(
        IPlanningProvider provider,
        ProviderPush push,
        EventEntry row,
        string series,
        CancellationToken ct
    )
    {
        var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
        var missing = new ApiErrorException("calendar_event_missing", 404);
        RemoteEvent? held;
        string? etag = null;
        try
        {
            held = await provider.ReadOccurrence(series, row.OriginalStartUtc, row.OriginalStartDate, ct);
            if (held == null || (held.Cancelled && !row.Cancelled && row.ExternalId == null))
            {
                await push.Refused(SyncQueues.Event, row.Id, missing, ct);
                return;
            }
            if (!row.Cancelled)
            {
                var edit = new EventPush(held.Id, Fields(row, text, held.Id, held.Etag));
                etag = held.Cancelled
                    ? await provider.RestoreEvent(edit, ct) ?? throw missing
                    : await provider.PushEvent(edit, ct);
            }
            else if (!held.Cancelled)
            {
                await provider.DeleteEvent(held.Id, held.Etag, ct);
            }
        }
        catch (ApiErrorException error) when (!SyncRules.Disconnected(error))
        {
            await push.Refused(SyncQueues.Event, row.Id, error, ct);
            return;
        }
        await push.Link(SyncQueues.Event, row.Id, row.Version, held.Id, etag, truncated, ct);
    }

    private async Task Update(IPlanningProvider provider, ProviderPush push, CancellationToken ct)
    {
        await using var list = await factory.CreateDbContextAsync(ct);
        var ids = await list
            .Events.AsNoTracking()
            .Where(row =>
                row.UserId == UserId
                && row.Provider == provider.Id
                && row.SyncState == SyncStates.PendingPush
                && row.ExternalEtag != null
                && !row.ReadOnly
            )
            .OrderBy(row => row.UpdatedUtc)
            .Select(row => row.Id)
            .Take(options.PushBatch)
            .ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var row = await db
                .Events.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == UserId && item.Id == id, ct);
            if (row is not { SyncState: SyncStates.PendingPush })
            {
                continue;
            }
            if (!(await push.Gate(db, SyncQueues.Event, id, ct)).Due)
            {
                continue;
            }
            var text = SyncQueues.Shorten(row.Description, provider.MaxDescription, out var truncated);
            var held = row.ExternalEtag ?? "";
            if (row is { DeletedUtc: not null, SeriesId: not null })
            {
                // The date went with its series or with an older rule of it. Deleting its copy would cancel the date.
                await push.Settle(SyncQueues.Event, id, row.Version, held, row.PushTruncated, ct);
                continue;
            }
            var gone = row.DeletedUtc != null || row.Cancelled;
            string? etag = null;
            try
            {
                if (gone)
                {
                    await provider.DeleteEvent(row.ExternalId!, held, ct);
                }
                else
                {
                    etag = await provider.PushEvent(
                        new(row.ExternalId!, Fields(row, text, row.ExternalId!, held), Repeat(row)),
                        ct
                    );
                }
            }
            catch (ApiErrorException error) when (!SyncRules.Disconnected(error))
            {
                await push.Failed(
                    SyncQueues.Event,
                    id,
                    error,
                    async () =>
                        await provider.ReadEvent(row.ExternalId!, ct) is { } remote
                            ? PlanningJson.Write(remote)
                            : null,
                    ct,
                    gone ? row.Version : null
                );
                continue;
            }
            await push.Settle(SyncQueues.Event, id, row.Version, etag, truncated, ct);
        }
    }

    // The fields of an event or occurrence. A series master also sends its repeat rule, see Repeat.
    private static CalendarUpdateRequestDto Fields(
        EventEntry row,
        string text,
        string externalId,
        string etag
    ) =>
        new(
            etag,
            externalId,
            row.Title,
            text,
            row.Zone ?? "UTC",
            row.StartDate,
            row.EndDate,
            row.StartUtc,
            row.EndUtc,
            "none",
            row.Location,
            row.Visibility,
            row.Transparency,
            row.ColorId,
            row.ReminderMode,
            PlanningJson.EventReminders(row.RemindersJson),
            PlanningJson.Attendees(row.AttendeesJson)
        );

    private static CalendarCreateRequestDto Draft(EventEntry row, string text) =>
        new(
            row.Id.ToString("N"),
            row.Title,
            text,
            row.Zone ?? "UTC",
            row.StartDate,
            row.EndDate,
            row.StartUtc,
            row.EndUtc,
            "none",
            row.Location,
            row.Visibility,
            row.Transparency,
            row.ColorId,
            row.ReminderMode,
            PlanningJson.EventReminders(row.RemindersJson)
        );

    // A series master writes its repeat rule with its fields. The rule is parsed and written again, never sent as
    // stored. A rule this app cannot parse leaves the remote rule as it is, and an occurrence never carries a rule.
    private static RepeatChange? Repeat(EventEntry row)
    {
        if (row.SeriesId != null)
        {
            return null;
        }
        if (row.RecurrenceRule == null)
        {
            return new(null);
        }
        return RecurrenceRule.TryParse(row.RecurrenceRule) is { } rule ? new(rule.ToRrule()) : null;
    }
}
