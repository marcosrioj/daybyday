using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.MarkMailNotificationsRead;

internal sealed class MarkMailNotificationsReadCommandHandler(MailStore store)
    : IRequestHandler<MarkMailNotificationsReadCommand, bool>
{
    public Task<bool> Handle(MarkMailNotificationsReadCommand command, CancellationToken ct)
    {
        var ids = command.Request.Ids;
        if (ids is not { Length: > 0 and <= MailStore.NotificationLimit } || ids.Contains(Guid.Empty))
        {
            throw new ApiErrorException("invalid_notification_ids");
        }
        ct.ThrowIfCancellationRequested();
        var read = ids.ToHashSet();
        // A new arrival after the browser opened the list stays unread.
        store.UpdateNotifications(current =>
            current.Select(item => read.Contains(item.Id) ? item with { Read = true } : item).ToArray()
        );
        return Task.FromResult(true);
    }
}
