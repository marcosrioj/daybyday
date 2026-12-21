using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Planning.Business.Overview.Abstractions;
using DayByDay.Planning.Business.Overview.Queries.GetChanges;
using DayByDay.Planning.Business.Overview.Queries.GetTodayContext;
using DayByDay.Planning.Business.Overview.Queries.SearchEverything;
using MediatR;

namespace DayByDay.Planning.Business.Overview.Service;

public sealed class OverviewService(ISender sender) : IOverviewService
{
    public async Task<TodayContextDto> Today(TodayContextRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Overview.Today");
        return await sender.Send(new GetTodayContextQuery(request), ct);
    }

    public async Task<SearchEverythingDto> Search(SearchEverythingRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Overview.Search");
        return await sender.Send(new SearchEverythingQuery(request), ct);
    }

    public async Task<ChangesDto> Changes(ChangesRequestDto request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var activity = FeatureTelemetry.Start("Overview.Changes");
        return await sender.Send(new GetChangesQuery(request), ct);
    }
}
