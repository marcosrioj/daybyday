using DayByDay.Models.Planning.Dtos.Overview;
using MediatR;

namespace DayByDay.Planning.Business.Overview.Queries.GetChanges;

public sealed record GetChangesQuery(ChangesRequestDto Request) : IRequest<ChangesDto>;
