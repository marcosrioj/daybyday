using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.CreateEvent;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteEvent;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteEvents;
using DayByDay.Planning.Business.TaskItem.Commands.PatchEvent;
using DayByDay.Planning.Business.TaskItem.Commands.SetEventCompletion;
using DayByDay.Planning.Business.TaskItem.Commands.UpdateEvent;
using DayByDay.Planning.Business.TaskItem.Queries.GetEvent;
using DayByDay.Planning.Business.TaskItem.Queries.GetEventChanges;
using DayByDay.Planning.Business.TaskItem.Queries.GetEvents;
using DayByDay.Planning.Business.TaskItem.Queries.SearchEvents;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

// Events in the local database. The contract keeps its original names so existing clients keep working.
public sealed class EventsService(ISender sender) : ICalendarService, IEventPatchService
{
    public async Task<CalendarPageDto> List(DateOnly from, DateOnly to, string zone, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Events.List");
        return await sender.Send(new GetEventsQuery(from, to, zone), ct);
    }

    public async Task<CalendarQueryPageDto> Search(CalendarQueryDto filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        using var activity = FeatureTelemetry.Start("Events.Search");
        return await sender.Send(new SearchEventsQuery(filter), ct);
    }

    public async Task<CalendarChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Events.Changes");
        return await sender.Send(new GetEventChangesQuery(sinceUtc), ct);
    }

    public async Task<CalendarEventDto> Get(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Events.Get");
        return await sender.Send(new GetEventQuery(id), ct);
    }

    public async Task<string> Create(CalendarCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Events.Create");
        return await sender.Send(new CreateEventCommand(request), ct);
    }

    public async Task<string> Update(string id, CalendarUpdateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Events.Update");
        return await sender.Send(new UpdateEventCommand(id, request), ct);
    }

    public async Task<string> Patch(string id, EventPatchDto patch, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(patch);
        using var activity = FeatureTelemetry.Start("Events.Patch");
        await sender.Send(new PatchEventCommand(id, patch), ct);
        return id;
    }

    public async Task<string> SetCompletion(
        string id,
        CalendarCompletionRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Events.SetCompletion");
        return await sender.Send(new SetEventCompletionCommand(id, request), ct);
    }

    public async Task<bool> Delete(string id, string etag, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Events.Delete");
        return await sender.Send(new DeleteEventCommand(id, etag), ct);
    }

    public async Task<CalendarBatchResultDto[]> DeleteBatch(
        CalendarBatchDeleteItemDto[] items,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Events.DeleteBatch");
        return await sender.Send(new DeleteEventsCommand(items), ct);
    }
}
