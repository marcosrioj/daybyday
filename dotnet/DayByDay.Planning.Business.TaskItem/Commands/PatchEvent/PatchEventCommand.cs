using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PatchEvent;

// Answers the new etag of the event or of the date that changed.
internal sealed record PatchEventCommand(string Id, EventPatchDto Patch) : IRequest<string>;
