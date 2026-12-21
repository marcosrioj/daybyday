using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ImportGoogle;

// Returns the import report as JSON text because a command returns a simple value.
internal sealed record ImportGoogleCommand(bool DryRun) : IRequest<string>;
