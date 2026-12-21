using DayByDay.Models.Planning.Dtos.Planner;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

// Partial edits of one occurrence or a whole series. A field left out is unchanged and a null clears it.
public interface IEventPatchService
{
    Task<string> Patch(string id, EventPatchDto patch, CancellationToken ct);
}
