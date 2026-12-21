using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UndoRecordChange;

internal sealed record UndoRecordChangeCommand(string? Kind, string? RecordId, Guid? OperationId)
    : IRequest<Guid>;
