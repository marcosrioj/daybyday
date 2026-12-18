using MediatR;

namespace DayByDay.Automation;

public record SaveRoutineCommand(Routine Value, bool Create) : IRequest<Guid>;
