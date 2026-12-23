using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteProviderLists;

// Held is what the provider holds, which says which tasks were in each list there.
internal sealed record DeleteProviderListsCommand(IPlanningProvider Provider, ImportData Held)
    : IRequest<SyncStepResult>;
