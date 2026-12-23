using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteTasks;

internal sealed record DeleteTasksCommand(TaskBatchDeleteItemDto[] Items) : IRequest<TaskBatchResultDto[]>;
