using MediatR;

namespace DayByDay.Automation;

public record RequestRunCommand(Guid RoutineId, RunRequest Request) : IRequest<Guid>;
