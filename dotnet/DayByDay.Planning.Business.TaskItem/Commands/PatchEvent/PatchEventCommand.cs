using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PatchEvent;

internal sealed record PatchEventCommand(string Id, EventPatchDto Patch) : IRequest<string>;
