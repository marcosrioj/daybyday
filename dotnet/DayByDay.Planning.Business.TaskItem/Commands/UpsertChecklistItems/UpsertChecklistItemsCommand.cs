using DayByDay.Models.Planning.Dtos.Checklist;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpsertChecklistItems;

internal sealed record UpsertChecklistItemsCommand(
    string TaskId,
    string? Etag,
    ChecklistItemUpsertDto[] Items
) : IRequest<ChecklistUpsertResultDto>;
