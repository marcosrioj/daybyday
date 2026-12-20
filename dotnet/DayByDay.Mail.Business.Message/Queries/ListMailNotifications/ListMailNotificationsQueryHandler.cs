using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.ListMailNotifications;

internal sealed class ListMailNotificationsQueryHandler(MailStore store)
    : IRequestHandler<ListMailNotificationsQuery, MailNotificationDto[]>
{
    public Task<MailNotificationDto[]> Handle(ListMailNotificationsQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(store.Notifications());
    }
}
