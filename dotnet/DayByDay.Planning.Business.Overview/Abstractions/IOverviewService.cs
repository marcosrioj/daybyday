using DayByDay.Models.Planning.Dtos.Overview;

namespace DayByDay.Planning.Business.Overview.Abstractions;

public interface IOverviewService
{
    Task<TodayContextDto> Today(TodayContextRequestDto request, CancellationToken ct);
    Task<SearchEverythingDto> Search(SearchEverythingRequestDto request, CancellationToken ct);
    Task<ChangesDto> Changes(ChangesRequestDto request, CancellationToken ct);
}
