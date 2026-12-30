using System.Globalization;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Recording;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsCharge;

// Copies an amount from the provider's invoice for a cost that no message reports. It takes the place of the estimate of
// that month, so the budget counts what was really paid.
internal sealed class RecordSmsChargeCommandHandler(
    IDbContextFactory<MessagesDbContext> factory,
    SmsLedger ledger,
    SmsAudit audit,
    TimeProvider clock
) : IRequestHandler<RecordSmsChargeCommand, bool>
{
    private const long MaxAmount = 100_000_000_000;

    public async Task<bool> Handle(RecordSmsChargeCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (
            !DateOnly.TryParseExact(
                request.Month + "-01",
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var month
            )
            || month > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)
        )
        {
            throw LineRules.Rejected("month", "Use a month that has begun, as YYYY-MM.");
        }
        if (
            request.Category
            is not (
                UsageEntry.Carrier
                or UsageEntry.Inbound
                or UsageEntry.Number
                or UsageEntry.Verification
                or UsageEntry.Registration
            )
        )
        {
            throw LineRules.Rejected(
                "category",
                "Use carrier, inbound, number, verification or registration."
            );
        }
        if (request.Currency is not { Length: 3 } currency || !currency.All(char.IsAsciiLetterUpper))
        {
            throw LineRules.Rejected("currency", "Use three capital letters such as USD.");
        }
        if (request.AmountMicros is < 0 or > MaxAmount)
        {
            throw LineRules.Rejected("amountMicros", "Use the amount in millionths of the currency.");
        }
        // The row of the first day holds the amount of the month.
        await ledger.Estimate(month, LineEntry.Twilio, request.Category, currency, 0, 0, ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockSpending(ct);
        var end = month.AddMonths(1);
        var rows = db.Usage.Where(row =>
            row.Provider == LineEntry.Twilio
            && row.Category == request.Category
            && row.Currency == currency
            && row.Day >= month
            && row.Day < end
        );
        var before = await rows.SumAsync(
            row => row.EstimatedMicros - row.SettledMicros + row.ActualMicros,
            ct
        );
        await rows.ExecuteUpdateAsync(
            set =>
                set.SetProperty(row => row.SettledMicros, row => row.EstimatedMicros)
                    .SetProperty(row => row.ActualMicros, 0),
            ct
        );
        await rows.Where(row => row.Day == month)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.ActualMicros, request.AmountMicros), ct);
        await transaction.CommitAsync(ct);
        await audit.Record(
            "sms_charge_record",
            new FieldChange(
                $"{request.Category} in {request.Month}",
                Amount(before, currency),
                Amount(request.AmountMicros, currency)
            )
        );
        return true;
    }

    private static string Amount(long micros, string currency) =>
        string.Create(CultureInfo.InvariantCulture, $"{micros / 1_000_000m:0.00####} {currency}");
}
