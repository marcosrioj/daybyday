using DayByDay.Models.Planning.Dtos.Overview;
using MediatR;

namespace DayByDay.Planning.Business.Overview.Queries.SearchEverything;

public sealed record SearchEverythingQuery(SearchEverythingRequestDto Request)
    : IRequest<SearchEverythingDto>;
