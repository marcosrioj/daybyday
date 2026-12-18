using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetGoogleTaskCompletion;

public sealed record SetGoogleTaskCompletionCommand(string Id, GoogleTaskCompletionRequestDto Request)
    : IRequest<string>;
