using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PushTaskLists;

// New also creates the lists that no provider holds yet.
internal sealed record PushTaskListsCommand(IPlanningProvider Provider, bool New) : IRequest<SyncStepResult>;
