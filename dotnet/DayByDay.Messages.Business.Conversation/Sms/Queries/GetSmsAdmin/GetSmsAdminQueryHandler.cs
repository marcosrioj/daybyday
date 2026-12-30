using System.Globalization;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Dtos.Admin;
using DayByDay.Security.Business.Session.Users.Abstractions;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsAdmin;

// The state of text messages for the whole installation. It counts rows of every user and opens none of them.
internal sealed class GetSmsAdminQueryHandler(
    IDbContextFactory<MessagesDbContext> factory,
    SmsPolicy policy,
    ISmsSetup setup,
    SmsInstallation installation,
    IUserDirectory users,
    TimeProvider clock
) : IRequestHandler<GetSmsAdminQuery, SmsAdminDto>
{
    private const int Months = 6;
    private static readonly TimeSpan Recent = TimeSpan.FromDays(7);

    public async Task<SmsAdminDto> Handle(GetSmsAdminQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        await using var db = await factory.CreateDbContextAsync(ct);
        var held = await db.Installations.AnyAsync(row => row.HeldUtc != null, ct);
        var lines = await db.Lines.AsNoTracking().OrderBy(row => row.CreatedUtc).ToArrayAsync(ct);
        var spent = await SmsLedger.Spent(db, policy.Provider ?? LineEntry.Twilio, today, ct);
        var spending = new SmsSpendingDto(
            policy.Prices.Currency,
            policy.BudgetMicros,
            spent,
            // Not even the shortest message is sent any more.
            spent + CostRules.Message(1, policy.Prices)
                > policy.BudgetMicros
        );
        return new(
            policy.Mode,
            policy.Stopped,
            held,
            Checks(lines, held, spending),
            new(setup.InboundUrl, setup.StatusUrl("{attemptRef}")),
            await Lines(db, lines, ct),
            await Backlog(db, now, ct),
            await Errors(db, now - Recent, ct),
            spending,
            await Usage(db, today, ct)
        );
    }

    // What live messages need, in the order an admin sets it up. No summary says a value.
    private SmsCheckDto[] Checks(LineEntry[] lines, bool held, SmsSpendingDto spending)
    {
        var real = lines
            .Where(row => row.Provider == LineEntry.Twilio && row.Status == LineEntry.Active)
            .ToArray();
        return
        [
            new(
                "credentials",
                setup.HasCredentials,
                "The host has the account ID and an API key of the provider."
            ),
            new(
                "signing",
                setup.HasSigningSecret,
                "The host has the secret that checks what the provider sends."
            ),
            new(
                "hostname",
                setup.InboundUrl != null,
                "The installation has a public address for the provider."
            ),
            new(
                "installation",
                installation.Known && !held,
                "The installation has a name, and nothing is held after a restore."
            ),
            new("verify_service", policy.VerifyService != null, "The service for one-time codes is set."),
            new("line", real.Length > 0, "An active service number of the provider is saved."),
            new(
                "registration",
                real.Length > 0 && real.All(row => LineRules.Settled(row.Registration)),
                "Every active number has a recorded registration, or a record that it needs none."
            ),
            new(
                "opt_out",
                real.Length > 0 && real.All(row => row.OptOutReady),
                "The opt-out answers of every active number were checked."
            ),
            new("budget", !spending.Exhausted, "The budget of this month pays for another message."),
            new("mode", policy.Live, "Text messages are in live mode."),
        ];
    }

    private async Task<SmsLineDto[]> Lines(MessagesDbContext db, LineEntry[] lines, CancellationToken ct)
    {
        var assignments = await db
            .Assignments.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => row.EndedUtc == null)
            .ToDictionaryAsync(row => row.LineId, ct);
        var result = new List<SmsLineDto>(lines.Length);
        foreach (var line in lines)
        {
            SmsAssignmentDto? assignment = null;
            if (assignments.TryGetValue(line.Id, out var row))
            {
                // Empty for an account that is disabled.
                var profile = await users.Find(row.UserId, ct);
                assignment = new(row.UserId, profile?.Email ?? "", row.CreatedUtc, row.SuspendedUtc != null);
            }
            result.Add(
                new(
                    line.Id,
                    line.Provider,
                    line.Label,
                    PhoneRules.Mask(line.Phone),
                    line.Status,
                    line.Generation,
                    line.Registration,
                    line.RegistrationReference,
                    line.RegistrationCheckedUtc,
                    line.OptOutReady,
                    line.OptOutCheckedUtc,
                    line.QuarantineUntilUtc,
                    line.LastInboundUtc,
                    line.LastStatusUtc,
                    assignment,
                    line.Version
                )
            );
        }
        return [.. result];
    }

    private static async Task<SmsBacklogDto> Backlog(
        MessagesDbContext db,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var orders = db.Dispatches.IgnoreQueryFilters().Where(row => row.State != DispatchEntry.Done);
        var receipts = db.Receipts.IgnoreQueryFilters().Where(row => row.State == ReceiptEntry.Waiting);
        var since = now - Recent;
        var oldestOrder = await orders
            .Where(row => row.NotBeforeUtc <= now)
            .MinAsync(row => (DateTimeOffset?)row.NotBeforeUtc, ct);
        var oldestReceipt = await receipts.MinAsync(row => (DateTimeOffset?)row.CreatedUtc, ct);
        return new(
            await orders.CountAsync(ct),
            await receipts.CountAsync(ct),
            await db
                .Attempts.IgnoreQueryFilters()
                .CountAsync(row => row.Status == AttemptEntry.Unknown && row.CreatedUtc >= since, ct),
            oldestOrder == null || oldestReceipt < oldestOrder ? oldestReceipt : oldestOrder
        );
    }

    private static async Task<SmsErrorDto[]> Errors(
        MessagesDbContext db,
        DateTimeOffset since,
        CancellationToken ct
    )
    {
        var attempts = db.Attempts.IgnoreQueryFilters().Where(row => row.UpdatedUtc >= since);
        var codes = await attempts
            .Where(row => row.ErrorCode != null)
            .GroupBy(row => row.ErrorCode!.Value)
            .Select(group => new
            {
                Code = group.Key,
                Count = group.Count(),
                LastUtc = group.Max(row => row.UpdatedUtc),
            })
            .ToArrayAsync(ct);
        var lost = attempts.Where(row => row.Status == AttemptEntry.Unknown);
        var count = await lost.CountAsync(ct);
        var errors = codes
            .Select(row => new SmsErrorDto(
                StatusRules.Reason(row.Code) ?? "provider_error",
                row.Code,
                row.Count,
                row.LastUtc
            ))
            .ToList();
        if (count > 0)
        {
            errors.Add(new("no_answer", null, count, await lost.MaxAsync(row => row.UpdatedUtc, ct)));
        }
        return [.. errors.OrderByDescending(row => row.Count).ThenBy(row => row.Code)];
    }

    private static async Task<SmsUsageDto[]> Usage(MessagesDbContext db, DateOnly today, CancellationToken ct)
    {
        var from = new DateOnly(today.Year, today.Month, 1).AddMonths(1 - Months);
        var rows = await db
            .Usage.Where(row => row.Day >= from)
            .GroupBy(row => new
            {
                row.Day.Year,
                row.Day.Month,
                row.Provider,
                row.Category,
                row.Currency,
            })
            .Select(group => new
            {
                group.Key,
                Units = group.Sum(row => row.Units),
                Estimated = group.Sum(row => row.EstimatedMicros - row.SettledMicros),
                Actual = group.Sum(row => row.ActualMicros),
            })
            .ToArrayAsync(ct);
        return
        [
            .. rows.Where(row => row.Units != 0 || row.Estimated != 0 || row.Actual != 0)
                .OrderByDescending(row => row.Key.Year)
                .ThenByDescending(row => row.Key.Month)
                .ThenBy(row => row.Key.Provider, StringComparer.Ordinal)
                .ThenBy(row => row.Key.Category, StringComparer.Ordinal)
                .Select(row => new SmsUsageDto(
                    string.Create(CultureInfo.InvariantCulture, $"{row.Key.Year:0000}-{row.Key.Month:00}"),
                    row.Key.Provider,
                    row.Key.Category,
                    row.Key.Currency,
                    row.Units,
                    row.Estimated,
                    row.Actual
                )),
        ];
    }
}
