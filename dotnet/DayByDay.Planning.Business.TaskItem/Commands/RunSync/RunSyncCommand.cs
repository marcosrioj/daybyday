using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.RunSync;

// Returns the run report as JSON text because a command returns a simple value. With OnlyIfDue, a run that is not due
// yet answers the JSON text "null" and does not read Google.
internal sealed record RunSyncCommand(bool OnlyIfDue) : IRequest<string>;
