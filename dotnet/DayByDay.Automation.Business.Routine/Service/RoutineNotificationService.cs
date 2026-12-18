using DayByDay.Automation.Business.Routine.Abstractions;
using DayByDay.Automation.Business.Routine.Commands.InitializeRoutines;
using DayByDay.Common.Infrastructure.Telemetry;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Service;

internal sealed class RoutineNotificationService(ISender sender) : IRoutineNotificationService
{
    public async Task InitializeDefaults(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Routine.InitializeDefaults");
        await sender.Send(new RoutinesInitializeRoutinesCommand(), ct);
    }
}
