using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.WatchProvider;

// Answers the code of the failure when the provider could not be watched.
internal sealed record WatchProviderCommand(IPlanningProvider Provider) : IRequest<string?>;
