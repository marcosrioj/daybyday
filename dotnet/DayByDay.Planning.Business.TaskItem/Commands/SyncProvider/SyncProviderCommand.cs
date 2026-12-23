using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SyncProvider;

// New also sends the records that no provider holds yet. Answers null when the provider turned out not to be connected.
internal sealed record SyncProviderCommand(IPlanningProvider Provider, bool New) : IRequest<SyncReportDto?>;
