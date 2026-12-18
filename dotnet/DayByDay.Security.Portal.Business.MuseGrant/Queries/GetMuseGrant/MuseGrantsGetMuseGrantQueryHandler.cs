using DayByDay.Models.Security.Dtos.MuseGrant;
using DayByDay.Security.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Security.Portal.Business.MuseGrant.Queries.GetMuseGrant;

public sealed class MuseGrantsGetMuseGrantQueryHandler(IMuseGrantStore grants)
    : IRequestHandler<MuseGrantsGetMuseGrantQuery, MuseGrantDto>
{
    public async Task<MuseGrantDto> Handle(MuseGrantsGetMuseGrantQuery query, CancellationToken ct)
    {
        var grant = await grants.Current(ct);
        return new MuseGrantDto { Enabled = grant != null, ExpiresUtc = grant?.ExpiresUtc };
    }
}
