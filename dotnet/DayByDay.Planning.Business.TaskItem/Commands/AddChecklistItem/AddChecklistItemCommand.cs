using DayByDay.Models.Planning.Dtos.Checklist;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.AddChecklistItem;

internal sealed record AddChecklistItemCommand(
    string TaskId,
    string? Etag,
    ChecklistItemCreateRequestDto Item
) : IRequest<string>;
