using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSyncStatus;

internal sealed record GetSyncStatusQuery : IRequest<SyncStatusDto>;
