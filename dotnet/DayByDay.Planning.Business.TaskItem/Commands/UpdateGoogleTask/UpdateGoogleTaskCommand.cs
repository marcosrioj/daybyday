using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateGoogleTask;

public sealed record UpdateGoogleTaskCommand(string Id, GoogleTaskUpdateRequestDto Request)
    : IRequest<string>;
