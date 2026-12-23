using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PushTasks;

// New also creates the tasks that no provider holds yet.
internal sealed record PushTasksCommand(IPlanningProvider Provider, bool New) : IRequest<SyncStepResult>;
