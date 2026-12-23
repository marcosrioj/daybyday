using DayByDay.Models.Security.Dtos.McpAccess;

namespace DayByDay.Security.Business.Session.Activity.Abstractions;

public interface IMcpAccessService
{
    Task<McpAccessDto> Status(CancellationToken ct);
    Task<McpSettingsDto> Settings(CancellationToken ct);
    Task<bool> SaveSettings(McpSettingsDto settings, CancellationToken ct);

    // Whether the assistant that makes the request read the user's questions and answers in the last hour.
    Task<bool> HasReadMemory(CancellationToken ct);
}
