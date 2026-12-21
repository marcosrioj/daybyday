using DayByDay.Models.Planning.Dtos.Checklist;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateChecklistItem;

internal sealed record UpdateChecklistItemCommand(
    string TaskId,
    string ItemId,
    ChecklistItemUpdateRequestDto Item
) : IRequest<bool>;
