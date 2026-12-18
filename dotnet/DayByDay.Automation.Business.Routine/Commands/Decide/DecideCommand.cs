using MediatR;

namespace DayByDay.Automation;

public record DecideCommand(Guid Id, string Action) : IRequest<bool>;
