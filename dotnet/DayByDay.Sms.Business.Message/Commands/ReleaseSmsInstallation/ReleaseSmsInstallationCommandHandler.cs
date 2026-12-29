using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.Commands.CatchUpSms;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.ReleaseSmsInstallation;

// An admin confirms that this installation took the place of the one its database came from. The opt-outs that the provider
// received since the copy was made are read first, and without them nothing is released. False when nothing was held.
internal sealed class ReleaseSmsInstallationCommandHandler(
    IDbContextFactory<SmsDbContext> factory,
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
        await audit.Record(
            "sms_release",
            new FieldChange("Text messages", "Held after a restore", "Released")
        );
        return true;
    }
}
