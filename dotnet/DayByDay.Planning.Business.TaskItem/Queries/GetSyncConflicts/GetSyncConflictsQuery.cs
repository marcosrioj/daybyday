using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetSyncConflicts;

internal sealed record GetSyncConflictsQuery : IRequest<SyncConflictPageDto>;
