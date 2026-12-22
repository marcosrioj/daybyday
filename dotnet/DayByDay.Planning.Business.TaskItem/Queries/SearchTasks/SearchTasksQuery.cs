using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchTasks;

internal sealed record SearchTasksQuery(TaskQueryDto Filter) : IRequest<TaskQueryPageDto>;
