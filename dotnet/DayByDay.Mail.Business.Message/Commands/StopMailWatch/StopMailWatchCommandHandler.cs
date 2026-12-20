using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.StopMailWatch;

// Stop at Gmail when possible. The local cursor is cleared either way, so later pushes are ignored.
internal sealed class StopMailWatchCommandHandler(
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    MailStore store
) : IRequestHandler<StopMailWatchCommand, bool>
{
    public async Task<bool> Handle(StopMailWatchCommand command, CancellationToken ct)
    {
        var stopped = false;
        if (await credentials.GetAccess(ct) is { } access)
        {
            await gmail.StopWatch(access.Token, ct);
            stopped = true;
        }
        store.Update(state =>
            state with
            {
                WatchEmail = null,
                HistoryId = null,
                Progress = null,
                WatchExpiresUtc = null,
                Handled = [],
            }
        );
        return stopped;
    }
}
