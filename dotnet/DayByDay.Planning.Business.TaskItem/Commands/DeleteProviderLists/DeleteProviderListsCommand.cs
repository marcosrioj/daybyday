using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteProviderLists;

internal sealed record DeleteProviderListsCommand(IPlanningProvider Provider) : IRequest<SyncStepResult>;
