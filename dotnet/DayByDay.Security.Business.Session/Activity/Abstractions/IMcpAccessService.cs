using DayByDay.Models.Security.Dtos.McpAccess;

namespace DayByDay.Security.Business.Session.Activity.Abstractions;

public interface IMcpAccessService
{
    Task<McpAccessDto> Status(CancellationToken ct);
}
