using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ImportPlanning;

// Returns the import report as JSON text because a command returns a simple value.
internal sealed record ImportPlanningCommand(bool DryRun) : IRequest<string>;
