using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskChanges;

internal sealed record GetTaskChangesQuery(DateTimeOffset SinceUtc) : IRequest<TaskChangePageDto>;
