using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateTask;

internal sealed record UpdateTaskCommand(string Id, TaskUpdateRequestDto Request) : IRequest<string>;
