using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTasks;

internal sealed record GetTasksQuery() : IRequest<TaskPageDto>;
