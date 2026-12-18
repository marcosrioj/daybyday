using DayByDay.Models.Security.Dtos.Session;

namespace DayByDay.Security.Business.Session.Abstractions;

public interface ISessionService
{
    Task<SessionDto> Get(string csrf, CancellationToken ct);
    Task<string> Begin(GoogleClientRequestDto client, string browser, CancellationToken ct);
    Task<bool> Complete(string browser, string state, string code, CancellationToken ct);
    Task<bool> Disconnect(CancellationToken ct);
}
