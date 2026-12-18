using DayByDay.Automation.Business.Routine.Abstractions;
using DayByDay.Models.Security.Notifications;
using MediatR;

namespace DayByDay.Automation.Business.Routine.Notifications;

internal sealed class VaultUnlockedNotificationHandler(IRoutineNotificationService service)
    : INotificationHandler<VaultUnlockedNotification>
{
    public Task Handle(VaultUnlockedNotification notification, CancellationToken ct) =>
        service.InitializeDefaults(ct);
}
