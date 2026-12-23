using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PatchTasks;

internal sealed record PatchTasksCommand(TaskPatchItemDto[] Items) : IRequest<TaskBatchResultDto[]>;
