using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.Commands.CatchUpSms;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace DayByDay.Sms.Business.Message.Commands.MaintainSms;

internal sealed class MaintainSmsCommandHandler(
    IDbContextFactory<SmsDbContext> factory,
    SmsPolicy policy,
    SmsLedger ledger,
    SmsInstallation installation,
    ILookupDigest digest,
    ISender sender,
    ILogger<MaintainSmsCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<MaintainSmsCommand, bool>
{
    // How often the provider's list of received messages is compared with the ones that arrived here.
    private static readonly TimeSpan CatchUpEvery = TimeSpan.FromHours(1);

    // A message that belonged to nobody keeps no text. The row stays this long so that a repeated delivery is recognized.
    private static readonly TimeSpan KeepDropped = TimeSpan.FromDays(30);

    public async Task<bool> Handle(MaintainSmsCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await Identify(db, ct);
        if (row.HeldUtc != null)
        {
            return false;
        }
        await Rent(db, ct);
        await Purge(db, ct);
        var now = clock.GetUtcNow();
        if (policy.Live && row.InboundCheckedUtc <= now - CatchUpEvery)
        {
            try
            {
                await sender.Send(new CatchUpSmsCommand(), ct);
            }
            catch (ApiErrorException error)
            {
                // The provider is not reachable. After a day without this look nothing is sent any more.
                logger.LogWarning("The received text messages were not compared ({Reason}).", error.Message);
            }
        }
        return true;
    }

    // The first start names the installation. Another name later means that this database came from another installation,
    // which may have sent everything that still waits here.
    private async Task<InstallationEntry> Identify(SmsDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var identity = installation.Identity(digest);
        var row = await db.Installations.AsNoTracking().SingleOrDefaultAsync(ct);
        if (row == null)
        {
            row = new()
            {
                Id = InstallationEntry.Only,
                Identity = identity,
                InboundCheckedUtc = now,
                CreatedUtc = now,
                UpdatedUtc = now,
            };
            db.Installations.Add(row);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException error)
                when (error.InnerException
                        is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
                )
            {
                db.ChangeTracker.Clear();
                row = await db.Installations.AsNoTracking().SingleAsync(ct);
            }
        }
        if (row.Identity == identity || row.HeldUtc != null)
        {
            return row;
        }
        await Hold(db, now, ct);
        logger.LogWarning("Text messages are held, because this database came from another installation.");
        return await db.Installations.AsNoTracking().SingleAsync(ct);
    }

    // Nothing that another installation planned happens here: no message that waits, no code and no phone that was proved
    // there. The people keep their conversations, and who opted out stays opted out.
    private static async Task Hold(SmsDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Installations.ExecuteUpdateAsync(
            set => set.SetProperty(row => row.HeldUtc, now).SetProperty(row => row.UpdatedUtc, now),
            ct
        );
        var waiting = db
            .Dispatches.IgnoreQueryFilters()
            .Where(row => row.State == DispatchEntry.Queued || row.State == DispatchEntry.Claimed);
        await db
            .Messages.IgnoreQueryFilters()
            .Where(row => row.State == SmsStates.Pending && waiting.Any(order => order.Id == row.Id))
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, SmsStates.Cancelled)
                        .SetProperty(row => row.Reason, "restored")
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        await waiting.ExecuteUpdateAsync(set => set.SetProperty(row => row.State, DispatchEntry.Done), ct);
        await db
            .Codes.IgnoreQueryFilters()
            .Where(row => row.UsedUtc == null && row.RevokedUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.RevokedUtc, now), ct);
        await db
            .Verifications.IgnoreQueryFilters()
            .Where(row => row.State == VerificationEntry.Pending)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, VerificationEntry.Replaced)
                        .SetProperty(row => row.FinishedUtc, now),
                ct
            );
        await db
            .Phones.IgnoreQueryFilters()
            .Where(row => row.RevokedUtc == null)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.RevokedUtc, now)
                        .SetProperty(row => row.Version, row => row.Version + 1)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        await transaction.CommitAsync(ct);
    }

    // The rent of a month counts once for each number, on the first day.
    private async Task Rent(SmsDbContext db, CancellationToken ct)
    {
        if (!policy.Live)
        {
            return;
        }
        var numbers = await db.Lines.CountAsync(
            row => row.Provider == LineEntry.Twilio && row.Status != LineEntry.Retired,
            ct
        );
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var month = new DateOnly(today.Year, today.Month, 1);
        var prices = policy.Prices;
        var counted = await db
            .Usage.Where(row =>
                row.Day == month
                && row.Provider == LineEntry.Twilio
                && row.Category == UsageEntry.Number
                && row.Currency == prices.Currency
            )
            .Select(row => row.Units)
            .SingleOrDefaultAsync(ct);
        if (numbers > counted)
        {
            var added = numbers - counted;
            await ledger.Estimate(
                month,
                LineEntry.Twilio,
                UsageEntry.Number,
                prices.Currency,
                added,
                added * prices.Number,
                ct
            );
        }
    }

    private async Task Purge(SmsDbContext db, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var dropped = now - KeepDropped;
        await db.Counters.Where(row => row.ExpiresUtc < now).ExecuteDeleteAsync(ct);
        await db
            .Receipts.IgnoreQueryFilters()
            .Where(row => row.UserId == null && row.CreatedUtc < dropped)
            .ExecuteDeleteAsync(ct);
    }
}
