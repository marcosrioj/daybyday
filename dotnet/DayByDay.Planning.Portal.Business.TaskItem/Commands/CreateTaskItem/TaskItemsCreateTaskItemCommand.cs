using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Portal.Business.TaskItem.Commands.CreateTaskItem;

public sealed record TaskItemsCreateTaskItemCommand(TaskItemCreateRequestDto Request) : IRequest<Guid>;
