using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Sms.Commands.CatchUpSms;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Business.Conversation.Sms.Recording;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ReleaseSmsInstallation;

// An admin confirms that this installation took the place of the one its database came from. The opt-outs that the provider
// received since the copy was made are read first, and without them nothing is released. False when nothing was held.
internal sealed class ReleaseSmsInstallationCommandHandler(
    IDbContextFactory<MessagesDbContext> factory,
    SmsInstallation installation,
    SmsPolicy policy,
    ILookupDigest digest,
    SmsAudit audit,
    ISender sender,
    TimeProvider clock
) : IRequestHandler<ReleaseSmsInstallationCommand, bool>
{
    public async Task<bool> Handle(ReleaseSmsInstallationCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await db.Installations.AnyAsync(row => row.HeldUtc != null, ct))
        {
            return false;
        }
        if (policy.Live)
        {
            await sender.Send(new CatchUpSmsCommand(), ct);
        }
        var now = clock.GetUtcNow();
        var identity = installation.Identity(digest);
        await db.Installations.ExecuteUpdateAsync(
            set =>
                set.SetProperty(row => row.Identity, identity)
                    .SetProperty(row => row.HeldUtc, (DateTimeOffset?)null)
                    .SetProperty(row => row.UpdatedUtc, now),
            ct
        );
        await audit.Record("sms_release", new FieldChange("Messages", "Held after a restore", "Released"));
        return true;
    }
}
