using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.EditTask;

// The one edit behind an update, a partial edit and a completion. Action names it in the activity log and Operation in
// the history of the task.
internal sealed record EditTaskCommand(
    string Id,
    string? Etag,
    TaskEdit Edit,
    string Action = "task_update",
    string Operation = "update"
) : IRequest<RecordEditResult>;
