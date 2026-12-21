using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.CreateCalendarEvent;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteCalendarEvent;
using DayByDay.Planning.Business.TaskItem.Commands.SetCalendarCompletion;
using DayByDay.Planning.Business.TaskItem.Commands.UpdateCalendarEvent;
using DayByDay.Planning.Business.TaskItem.Queries.GetCalendar;
using DayByDay.Planning.Business.TaskItem.Queries.GetCalendarChanges;
using DayByDay.Planning.Business.TaskItem.Queries.GetCalendarEvent;
using DayByDay.Planning.Business.TaskItem.Queries.SearchCalendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class CalendarService(ISender sender) : ICalendarService
{
    public async Task<CalendarPageDto> List(DateOnly from, DateOnly to, string zone, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Calendar.List");
        return await sender.Send(new GetCalendarQuery(from, to, zone), ct);
    }

    public async Task<CalendarQueryPageDto> Search(CalendarQueryDto filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        using var activity = FeatureTelemetry.Start("Calendar.Search");
        return await sender.Send(new SearchCalendarQuery(filter), ct);
    }

    public async Task<CalendarChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Calendar.Changes");
        return await sender.Send(new GetCalendarChangesQuery(sinceUtc), ct);
    }

    public async Task<CalendarEventDto> Get(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Calendar.Get");
        return await sender.Send(new GetCalendarEventQuery(id), ct);
    }

    public async Task<string> Create(CalendarCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Calendar.Create");
        return await sender.Send(new CreateCalendarEventCommand(request), ct);
    }

    public async Task<string> Update(string id, CalendarUpdateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Calendar.Update");
        return await sender.Send(new UpdateCalendarEventCommand(id, request), ct);
    }

    public async Task<string> SetCompletion(
        string id,
        CalendarCompletionRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Calendar.SetCompletion");
        return await sender.Send(new SetCalendarCompletionCommand(id, request), ct);
    }

    public async Task<bool> Delete(string id, string etag, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Calendar.Delete");
        return await sender.Send(new DeleteCalendarEventCommand(id, etag), ct);
    }
}
