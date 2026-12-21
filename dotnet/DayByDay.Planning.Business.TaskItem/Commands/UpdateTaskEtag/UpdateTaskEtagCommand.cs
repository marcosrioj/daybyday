using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateTaskEtag;

internal sealed record UpdateTaskEtagCommand(string Id, GoogleTaskUpdateRequestDto Request)
    : IRequest<string>;
