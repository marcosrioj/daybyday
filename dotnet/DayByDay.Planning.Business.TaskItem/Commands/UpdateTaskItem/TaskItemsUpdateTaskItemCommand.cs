using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateTaskItem;

public sealed record TaskItemsUpdateTaskItemCommand(Guid Id, TaskItemUpdateRequestDto Request)
    : IRequest<Guid>;
