using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateTask;

internal sealed record UpdateTaskCommand(string Id, GoogleTaskUpdateRequestDto Request) : IRequest<string>;
