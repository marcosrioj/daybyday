using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateTask;

internal sealed record CreateTaskCommand(TaskCreateRequestDto Request) : IRequest<string>;
