using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.StopMailWatch;

// Stop at the provider when possible. The local position is cleared either way, so later pushes are ignored.
internal sealed class StopMailWatchCommandHandler(Mailboxes mailboxes, MailStore store)
    : IRequestHandler<StopMailWatchCommand, bool>
{
    public async Task<bool> Handle(StopMailWatchCommand command, CancellationToken ct)
    {
        var stopped = false;
        if (await mailboxes.Find(ct) is { } access)
        {
            await access.Provider.StopWatch(access.Token, ct);
            stopped = true;
        }
        store.Update(state =>
            state with
            {
                WatchProvider = null,
                WatchEmail = null,
                Position = null,
                Resume = null,
                WatchExpiresUtc = null,
                Handled = [],
            }
        );
        return stopped;
    }
}
