using DayByDay.Models.Security.Dtos.Activity;

namespace DayByDay.Security.Business.Session.Activity.Abstractions;

public interface IActivityService
{
    Task<ActivityPageDto> List(
        int offset,
        int limit,
        string? status,
        string? action,
        string? source,
        Guid? interactionId,
        CancellationToken ct,
        bool changesOnly = false,
        bool includeChanges = false,
        string? target = null,
        string? search = null
    );
    Task<Guid> Append(ActivityAppendRequestDto request, Guid? mcpEntryId, bool viaApi, CancellationToken ct);
    Task<Guid> Start(
        string action,
        string target,
        string detail,
        CancellationToken ct,
        string source = "mcp"
    );
    Task<bool> Finish(Guid id, string status, string target, string outcome, CancellationToken ct);
}
