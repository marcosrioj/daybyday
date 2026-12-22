using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.StartMailWatch;

// Start or renew new mail notifications. Renewal keeps the current position so no message is skipped.
internal sealed class StartMailWatchCommandHandler(Mailboxes mailboxes, MailStore store)
    : IRequestHandler<StartMailWatchCommand, bool>
{
    public async Task<bool> Handle(StartMailWatchCommand command, CancellationToken ct)
    {
        if (!mailboxes.CanWatch)
        {
            throw new ApiErrorException("mail_push_unconfigured");
        }
        var access = await mailboxes.Require(ct);
        if (!access.Provider.CanWatch)
        {
            throw new ApiErrorException("mail_push_unconfigured");
        }
        var watch = await access.Provider.StartWatch(access.Token, ct);
        store.Update(state =>
        {
            var renew = state.Position != null && state.Watches(access.Provider.Id, access.Email);
            return state with
            {
                WatchProvider = access.Provider.Id,
                WatchEmail = access.Email,
                Position = renew ? state.Position : watch.Position,
                Resume = renew ? state.Resume : null,
                Handled = renew ? state.Handled : [],
                WatchExpiresUtc = watch.ExpiresUtc,
                LastError = null,
            };
        });
        return true;
    }
}
