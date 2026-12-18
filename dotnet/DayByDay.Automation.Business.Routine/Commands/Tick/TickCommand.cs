using MediatR;

namespace DayByDay.Automation;

public record TickCommand : IRequest<bool>;
