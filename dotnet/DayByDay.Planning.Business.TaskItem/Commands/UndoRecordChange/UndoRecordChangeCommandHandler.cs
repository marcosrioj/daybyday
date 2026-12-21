using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UndoRecordChange;

internal sealed class UndoRecordChangeCommandHandler(HistoryStore store)
    : IRequestHandler<UndoRecordChangeCommand, Guid>
{
    public Task<Guid> Handle(UndoRecordChangeCommand request, CancellationToken ct) =>
        store.Undo(request.Kind, request.RecordId, request.OperationId, ct);
}
