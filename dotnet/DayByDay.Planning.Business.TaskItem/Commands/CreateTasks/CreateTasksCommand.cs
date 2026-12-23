using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTasks;

internal sealed record CreateTasksCommand(TaskBatchCreateItemDto[] Items) : IRequest<TaskBatchResultDto[]>;
