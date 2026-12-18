using DayByDay.Models.Security.Dtos.Session;

namespace DayByDay.Security.Business.Session.Abstractions;

public interface ISessionService
{
    Task<SessionDto> Get(string? sessionToken, string csrf, CancellationToken ct);
    Task<(string SessionToken, string McpKey)> Setup(SessionSetupRequestDto request, CancellationToken ct);
    Task<string> Unlock(SessionUnlockRequestDto request, CancellationToken ct);
    Task<bool> Change(SessionChangeRequestDto request, CancellationToken ct);
    Task<bool> Lock(CancellationToken ct);
    Task<bool> Activity(string? sessionToken, CancellationToken ct);
}
