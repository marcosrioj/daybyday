using DayByDay.Models.Planning.Dtos.GoogleConnection;

namespace DayByDay.Planning.Business.TaskItem.Abstractions;

public interface IGoogleConnectionService
{
    Task<string> Authorize(GoogleAuthorizeRequestDto request, CancellationToken ct);
    Task<bool> Connect(GoogleConnectRequestDto request, CancellationToken ct);
    Task<bool> Disconnect(CancellationToken ct);
}
