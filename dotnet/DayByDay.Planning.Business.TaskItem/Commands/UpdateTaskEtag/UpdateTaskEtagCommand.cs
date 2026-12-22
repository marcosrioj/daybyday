using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateTaskEtag;

internal sealed record UpdateTaskEtagCommand(string Id, TaskUpdateRequestDto Request) : IRequest<string>;
