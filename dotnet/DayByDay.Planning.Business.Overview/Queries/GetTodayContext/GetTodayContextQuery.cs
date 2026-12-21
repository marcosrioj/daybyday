using DayByDay.Models.Planning.Dtos.Overview;
using MediatR;

namespace DayByDay.Planning.Business.Overview.Queries.GetTodayContext;

public sealed record GetTodayContextQuery(TodayContextRequestDto Request) : IRequest<TodayContextDto>;
