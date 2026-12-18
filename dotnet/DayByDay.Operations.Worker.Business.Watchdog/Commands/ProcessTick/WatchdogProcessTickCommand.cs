using MediatR;

namespace DayByDay.Operations.Worker.Business.Watchdog.Commands.ProcessTick;

public sealed record WatchdogProcessTickCommand : IRequest;
