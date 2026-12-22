using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTask;

internal sealed record GetTaskQuery(string Id, string ListId) : IRequest<TaskDto>;
