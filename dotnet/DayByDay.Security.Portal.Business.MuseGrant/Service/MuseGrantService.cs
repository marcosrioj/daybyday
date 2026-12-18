using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.MuseGrant;
using DayByDay.Security.Portal.Business.MuseGrant.Abstractions;
using DayByDay.Security.Portal.Business.MuseGrant.Commands.ConfigureMuseGrant;
using DayByDay.Security.Portal.Business.MuseGrant.Queries.GetMuseGrant;
using MediatR;

namespace DayByDay.Security.Portal.Business.MuseGrant.Service;

public sealed class MuseGrantService(ISender sender) : IMuseGrantService
{
    public async Task<MuseGrantDto> Get(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("MuseGrant.Get");
        return await sender.Send(new MuseGrantsGetMuseGrantQuery(), ct);
    }

    public async Task<string> Configure(MuseGrantConfigureRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("MuseGrant.Configure");
        return await sender.Send(new MuseGrantsConfigureMuseGrantCommand { Request = request }, ct);
    }
}
