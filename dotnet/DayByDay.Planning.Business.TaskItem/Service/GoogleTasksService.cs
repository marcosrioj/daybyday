using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.CompleteGoogleTaskDay;
using DayByDay.Planning.Business.TaskItem.Commands.CreateGoogleTask;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteGoogleTask;
using DayByDay.Planning.Business.TaskItem.Commands.SetGoogleTaskCompletion;
using DayByDay.Planning.Business.TaskItem.Commands.UpdateGoogleTask;
using DayByDay.Planning.Business.TaskItem.Commands.UpdateGoogleTaskEtag;
using DayByDay.Planning.Business.TaskItem.Queries.FindGoogleTask;
using DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTask;
using DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTaskChanges;
using DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTaskOccurrences;
using DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTasks;
using DayByDay.Planning.Business.TaskItem.Queries.SearchGoogleTasks;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class GoogleTasksService(ISender sender) : IGoogleTasksService
{
    public async Task<GoogleTaskPageDto> List(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("GoogleTasks.List");
        return await sender.Send(new GetGoogleTasksQuery(), ct);
    }

    public async Task<GoogleTaskQueryPageDto> Search(GoogleTaskQueryDto filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        using var activity = FeatureTelemetry.Start("GoogleTasks.Search");
        return await sender.Send(new SearchGoogleTasksQuery(filter), ct);
    }

    public async Task<GoogleTaskChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("GoogleTasks.Changes");
        return await sender.Send(new GetGoogleTaskChangesQuery(sinceUtc), ct);
    }

    public async Task<GoogleTaskDto> Find(string id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("GoogleTasks.Find");
        return await sender.Send(new FindGoogleTaskQuery(id), ct);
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

    // A batch dispatches the single-record action once per item, in order. One failure never stops the others.
    public async Task<GoogleTaskBatchResultDto[]> CreateBatch(
        GoogleTaskBatchCreateItemDto[] items,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("GoogleTasks.CreateBatch");
        var rows = BatchRules.Items(items);
        var results = new GoogleTaskBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            try
            {
                var task = rows[index]?.Task ?? throw new ApiErrorException("invalid_google_task");
                results[index] = new(index, await sender.Send(new CreateGoogleTaskCommand(task), ct), true);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                results[index] = Failed(index, null, error);
            }
        }
        return results;
    }

    public async Task<GoogleTaskBatchResultDto[]> UpdateBatch(
        GoogleTaskBatchUpdateItemDto[] items,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("GoogleTasks.UpdateBatch");
        var rows = BatchRules.Items(items);
        var results = new GoogleTaskBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            var id = rows[index]?.Id;
            try
            {
                var item = rows[index];
                if (item?.Task == null || id == null)
                {
                    throw new ApiErrorException("invalid_google_task");
                }
                results[index] = new(
                    index,
                    id,
                    true,
                    await sender.Send(new UpdateGoogleTaskEtagCommand(id, item.Task), ct)
                );
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                results[index] = Failed(index, id, error);
            }
        }
        return results;
    }

    private static GoogleTaskBatchResultDto Failed(int index, string? id, Exception error)
    {
        var body = ApiErrorCatalog.Describe(error);
        return new(index, id, false, null, new(body.Code, body.Message, body.Details));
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
