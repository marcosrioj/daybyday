using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PushTasks;

// Held is what the provider holds, which says in which list each task is there. New also creates the tasks that no
// provider holds yet.
internal sealed record PushTasksCommand(IPlanningProvider Provider, ImportData Held, bool New)
    : IRequest<SyncStepResult>;
