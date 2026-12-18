using MediatR;

namespace DayByDay.Automation;

public record ListRunsQuery : IRequest<Run[]>;
