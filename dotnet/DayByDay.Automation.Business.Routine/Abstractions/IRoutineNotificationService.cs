namespace DayByDay.Automation.Business.Routine.Abstractions;

internal interface IRoutineNotificationService
{
    Task InitializeDefaults(CancellationToken ct);
}
