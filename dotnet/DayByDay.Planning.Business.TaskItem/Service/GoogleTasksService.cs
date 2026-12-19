using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.CompleteGoogleTaskDay;
using DayByDay.Planning.Business.TaskItem.Commands.CreateGoogleTask;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteGoogleTask;
using DayByDay.Planning.Business.TaskItem.Commands.SetGoogleTaskCompletion;
using DayByDay.Planning.Business.TaskItem.Commands.UpdateGoogleTask;
using DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTask;
using DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTaskOccurrences;
using DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTasks;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class GoogleTasksService(ISender sender) : IGoogleTasksService
{
    public async Task<GoogleTaskPageDto> List(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("GoogleTasks.List");
        return await sender.Send(new GetGoogleTasksQuery(), ct);
    }

    public async Task<GoogleTaskDto> Get(string id, string listId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("GoogleTasks.Get");
        return await sender.Send(new GetGoogleTaskQuery(id, listId), ct);
    }

    public async Task<GoogleTaskOccurrencePageDto> Occurrences(
        DateOnly from,
        DateOnly to,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("GoogleTasks.Occurrences");
        return await sender.Send(new GetGoogleTaskOccurrencesQuery(from, to), ct);
    }

    public async Task<string> Create(GoogleTaskCreateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("GoogleTasks.Create");
        return await sender.Send(new CreateGoogleTaskCommand(request), ct);
    }

    public async Task<string> Update(string id, GoogleTaskUpdateRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("GoogleTasks.Update");
        return await sender.Send(new UpdateGoogleTaskCommand(id, request), ct);
    }

    public async Task<string> SetCompletion(
        string id,
        GoogleTaskCompletionRequestDto request,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("GoogleTasks.SetCompletion");
        return await sender.Send(new SetGoogleTaskCompletionCommand(id, request), ct);
    }

    public async Task<string> CompleteDay(string id, GoogleTaskDayRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("GoogleTasks.CompleteDay");
        return await sender.Send(new CompleteGoogleTaskDayCommand(id, request), ct);
    }

    public async Task<bool> Delete(string id, string listId, string etag, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("GoogleTasks.Delete");
        return await sender.Send(new DeleteGoogleTaskCommand(id, listId, etag), ct);
    }
}
