using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.StartMailWatch;

// Start or renew Gmail notifications. Renewal keeps the current cursor so no message is skipped.
internal sealed class StartMailWatchCommandHandler(
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    MailStore store,
    MailInstallation installation,
    MailEndpoint endpoint
) : IRequestHandler<StartMailWatchCommand, bool>
{
    public async Task<bool> Handle(StartMailWatchCommand command, CancellationToken ct)
    {
        var settings = installation.Read();
        if (
            endpoint.Push == null
            || settings.Topic == null
            || settings.Subscription == null
            || settings.ServiceAccount == null
        )
        {
            throw new ApiErrorException("mail_push_unconfigured");
        }
        var access = await credentials.GetAccess(ct) ?? throw new ApiErrorException("gmail_disconnected");
        var (history, expires) = await gmail.StartWatch(access.Token, settings.Topic, ct);
        store.Update(state =>
        {
            var renew =
                state.HistoryId != null
                && string.Equals(state.WatchEmail, access.Email, StringComparison.OrdinalIgnoreCase);
            return state with
            {
                WatchEmail = access.Email,
                HistoryId = renew ? state.HistoryId : history,
                Progress = renew ? state.Progress : null,
                Handled = renew ? state.Handled : [],
                WatchExpiresUtc = expires,
                LastError = null,
            };
        });
        return true;
    }
}
