using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IRecordsService
{
    // The tasks and events that have these IDs now, in no order. One that was deleted is missing from the answer.
    Task<RecordSummaryDto[]> Find(string[]? taskIds, string[]? eventIds, CancellationToken ct);

    // The tasks and events that came from these messages or entries of one provider, such as gmail. One message can have made
    // one of each.
    Task<SourceRecordDto[]> Made(string provider, string[] externalIds, CancellationToken ct);
}
