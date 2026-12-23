using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTask;

// With a list, the task has to be in it.
internal sealed record GetTaskQuery(string Id, string? ListId = null) : IRequest<TaskDto>;
