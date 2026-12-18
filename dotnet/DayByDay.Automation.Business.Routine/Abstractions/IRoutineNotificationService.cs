namespace DayByDay.Automation.Business.Routine.Abstractions;

public interface IRoutineNotificationService
{
    Task InitializeDefaults(CancellationToken ct);
}
