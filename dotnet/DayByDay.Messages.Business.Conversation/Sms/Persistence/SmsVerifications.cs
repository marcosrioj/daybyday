using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Persistence;

// Sends a one-time code, for a first request and for a repeated one. The limits count before the provider is asked, by
// user, by phone, by address and for the whole installation.
internal sealed class SmsVerifications(
    SmsProviders providers,
    SmsPolicy policy,
    SmsLedger ledger,
    ILookupDigest digest,
    ISmsCaller caller,
    TimeProvider clock
)
{
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    public async Task<string> Send(MessagesDbContext db, string number, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var provider = policy.Provider ?? throw new ApiErrorException("sms_disabled", 409);
        if (policy.Stopped || await db.Installations.AnyAsync(row => row.HeldUtc != null, ct))
        {
            throw new ApiErrorException("sms_stopped", 409);
        }
        var prices = policy.Prices;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (await SmsLedger.Spent(db, provider, today, ct) + prices.Verify > policy.BudgetMicros)
        {
            throw new ApiErrorException("sms_budget", 409);
        }
        await Take("verify_user", db.UserScope.ToString("N"), Day, VerificationRules.UserPerDay);
        await Take("verify_phone", number, Day, VerificationRules.PhonePerDay);
        await Take("verify_address", caller.Address ?? "none", Hour, VerificationRules.AddressPerHour);
        await Take("verify_all", "all", Day, policy.VerifyDaily);

        var started = await providers.Verifier.Start(number, WordingRules.English);
        if (started.Reference == null)
        {
            throw started.Reason == "too_many"
                ? VerificationRules.TooMany(now, Hour)
                : new ApiErrorException("sms_verification_refused", 422)
                {
                    Details = new Dictionary<string, object?> { ["reason"] = started.Reason },
                };
        }
        await ledger.Estimate(
            today,
            provider,
            UsageEntry.Verification,
            prices.Currency,
            1,
            prices.Verify,
            ct
        );
        return started.Reference;

        async Task Take(string kind, string subject, TimeSpan window, int limit)
        {
            if (!await ledger.Take(kind, MessageDigests.Subject(digest, subject), window, limit, now, ct))
            {
                throw VerificationRules.TooMany(now, window);
            }
        }
    }
}
