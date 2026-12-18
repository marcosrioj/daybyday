using DayByDay.Models.Security.Dtos.MuseGrant;

namespace DayByDay.Security.Portal.Business.MuseGrant.Abstractions;

public interface IMuseGrantService
{
    Task<MuseGrantDto> Get(CancellationToken ct);
    Task<string> Configure(MuseGrantConfigureRequestDto request, CancellationToken ct);
}
