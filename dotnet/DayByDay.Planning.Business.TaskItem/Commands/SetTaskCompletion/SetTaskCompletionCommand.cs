using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetTaskCompletion;

internal sealed record SetTaskCompletionCommand(string Id, GoogleTaskCompletionRequestDto Request)
    : IRequest<string>;
