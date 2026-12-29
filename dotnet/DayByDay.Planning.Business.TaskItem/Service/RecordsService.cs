using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Queries.GetRecords;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Service;

public sealed class RecordsService(ISender sender) : IRecordsService
{
    public async Task<RecordSummaryDto[]> Find(string[]? taskIds, string[]? eventIds, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Records.Find");
        return await sender.Send(new GetRecordsQuery(taskIds, eventIds), ct);
    }
}
