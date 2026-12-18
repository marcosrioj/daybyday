using DayByDay.Models.Security.Dtos.McpGrant;

namespace DayByDay.Security.Business.McpGrant.Abstractions;

public interface IMcpGrantService
{
    Task<McpGrantDto> Get(CancellationToken ct);
    Task<string> Configure(McpGrantConfigureRequestDto request, CancellationToken ct);
}
