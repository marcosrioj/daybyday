using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.LinkProviderRecords;

// New also links the local records that match a remote one. Answers true when another account of the provider is
// connected.
internal sealed record LinkProviderRecordsCommand(IPlanningProvider Provider, ImportData Data, bool New)
    : IRequest<bool>;
