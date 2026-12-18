using DayByDay.Models.Security.Dtos.Session;

namespace DayByDay.Security.Business.Session.Abstractions;

public interface IGoogleConnection
{
    SessionDto Status(string csrf);
    string Begin(GoogleClientRequestDto client, string browser);
    Task<bool> Complete(string browser, string state, string code, CancellationToken ct);
    bool Disconnect();
}
