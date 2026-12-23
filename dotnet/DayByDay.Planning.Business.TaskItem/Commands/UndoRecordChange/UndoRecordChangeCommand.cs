using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UndoRecordChange;

// Without an operation it undoes the latest one that still stands, of one record or one kind when they are named.
internal sealed record UndoRecordChangeCommand(string? Kind, string? RecordId, string? Operation)
    : IRequest<UndoResultDto>;
