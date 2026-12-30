using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ResendSmsVerification;

// The code did not arrive. One minute has to pass between two messages, and a request sends three at most.
internal sealed class ResendSmsVerificationCommandHandler(
    SmsStore store,
    SmsPolicy policy,
    SmsVerifications verifications,
    TimeProvider clock
) : IRequestHandler<ResendSmsVerificationCommand, bool>
{
    public async Task<bool> Handle(ResendSmsVerificationCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        var row = await db
            .Verifications.AsNoTracking()
            .SingleOrDefaultAsync(
                row =>
                    row.Id == command.Id
                    && row.State == VerificationEntry.Pending
                    && row.Provider == policy.Provider,
                ct
            )
            ?? throw new ApiErrorException("sms_verification_ended", 409);
        if (row.ExpiresUtc <= now || row.Sends >= VerificationRules.MaxSends)
        {
            throw new ApiErrorException("sms_verification_ended", 409);
        }
        var wait = row.SentUtc + VerificationRules.ResendAfter - now;
        if (wait > TimeSpan.Zero)
        {
            throw new ApiErrorException("sms_limit", 429)
            {
                Details = new Dictionary<string, object?>
                {
                    ["retryAfterSeconds"] = (int)Math.Ceiling(wait.TotalSeconds),
                },
            };
        }
        // Counted before the message, so that two requests at the same time send one.
        var mine =
            await db
                .Verifications.Where(item =>
                    item.Id == row.Id && item.State == VerificationEntry.Pending && item.Sends == row.Sends
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(item => item.Sends, item => item.Sends + 1)
                            .SetProperty(item => item.SentUtc, now),
                    ct
                ) == 1;
        if (!mine)
        {
            throw ApiErrorException.Conflict;
        }
        var key = await store.Key(ct);
        var reference = await verifications.Send(db, key.OpenVerification(row.Id, row.Number), ct);
        if (reference != row.Reference)
        {
            // The provider started a new verification, which lives as long as the first one did.
            await db
                .Verifications.Where(item => item.Id == row.Id && item.State == VerificationEntry.Pending)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(item => item.Reference, reference)
                            .SetProperty(item => item.ExpiresUtc, now + VerificationRules.Life),
                    ct
                );
        }
        return true;
    }
}
