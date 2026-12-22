using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetTaskCompletion;

internal sealed record SetTaskCompletionCommand(string Id, TaskCompletionRequestDto Request)
    : IRequest<string>;
