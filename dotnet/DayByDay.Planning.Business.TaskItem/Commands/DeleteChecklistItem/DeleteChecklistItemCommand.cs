using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteChecklistItem;

internal sealed record DeleteChecklistItemCommand(string TaskId, string ItemId) : IRequest<bool>;
