using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PushEvents;

// New also creates the events that no provider holds yet.
internal sealed record PushEventsCommand(IPlanningProvider Provider, bool New) : IRequest<SyncStepResult>;
