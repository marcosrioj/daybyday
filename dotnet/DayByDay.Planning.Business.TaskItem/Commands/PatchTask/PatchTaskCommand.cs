using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PatchTask;

internal sealed record PatchTaskCommand(string Id, TaskPatchDto Patch) : IRequest<string>;
