using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.CheckSmsVerification;

// The provider checks the code. Its answer counts only for this user, this request and this phone, and only once. Proving
// a phone is not consent to messages: the new phone starts with everything off.
internal sealed class CheckSmsVerificationCommandHandler(
    SmsStore store,
    SmsPolicy policy,
    SmsProviders providers,
    MessageOrders orders,
    SmsConsents consents,
    SmsLedger ledger,
    MessageHistory history,
    ILookupDigest digest,
    TimeProvider clock
) : IRequestHandler<CheckSmsVerificationCommand, bool>
{
    // From ten in the evening to eight in the morning, and a date without a time counts from nine.
    private const int QuietFrom = 22 * 60;
    private const int QuietTo = 8 * 60;
    private const int DayMinute = 9 * 60;
    private const int Lead = 60;

    public async Task<bool> Handle(CheckSmsVerificationCommand command, CancellationToken ct)
    {
        var code = VerificationRules.ReadCode(command.Code)
            ?? throw ApiErrorException.Rejected("invalid_message", "code", "Type the digits of the code.");
        var zone = LocalTime.Find(command.Zone)
            ?? throw ApiErrorException.Rejected(
                "invalid_message",
                "zone",
                "Use an IANA time zone such as America/Toronto."
            );
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        var subject = MessageDigests.Subject(digest, db.UserScope.ToString("N"));
        if (
            !await ledger.Take(
                "verify_check",
                subject,
                TimeSpan.FromHours(1),
                VerificationRules.ChecksPerHour,
                now,
                ct
            )
        )
        {
            throw VerificationRules.TooMany(now, TimeSpan.FromHours(1));
        }
        // The try counts before the provider is asked, so that no answer gives more tries than allowed.
        var counted =
            await db
                .Verifications.Where(row =>
                    row.Id == command.Id
                    && row.State == VerificationEntry.Pending
                    && row.Provider == policy.Provider
                    && row.ExpiresUtc > now
                    && row.Checks < VerificationRules.MaxChecks
                )
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Checks, row => row.Checks + 1), ct)
            == 1;
        if (!counted)
        {
            throw Ended;
        }
        var request = await db.Verifications.AsNoTracking().SingleAsync(row => row.Id == command.Id, ct);
        var key = await store.Key(ct);
        var number = key.OpenVerification(request.Id, request.Number);
        switch (await providers.Verifier.Check(request.Reference ?? "", number, code))
        {
            case VerificationCheck.Approved:
                await Connect(db, key, request, number, zone, ct);
                return true;
            case VerificationCheck.Wrong when request.Checks < VerificationRules.MaxChecks:
                return false;
            case VerificationCheck.Unavailable:
                throw new ApiErrorException("sms_provider_unavailable", 502);
            default:
                await db
                    .Verifications.Where(row =>
                        row.Id == request.Id && row.State == VerificationEntry.Pending
                    )
                    .ExecuteUpdateAsync(
                        set =>
                            set.SetProperty(row => row.State, VerificationEntry.Failed)
                                .SetProperty(row => row.FinishedUtc, now),
                        ct
                    );
                throw Ended;
        }
    }

    private async Task Connect(
        MessagesDbContext db,
        UserKey key,
        VerificationEntry request,
        string number,
        TimeZoneInfo zone,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        // Someone with this number can have been added since the code was asked for.
        if (await db.Participants.AnyAsync(row => row.RemovedUtc == null && row.Digest == request.Digest, ct))
        {
            throw new ApiErrorException("message_participant_exists", 409);
        }
        var mine =
            await db
                .Verifications.Where(row => row.Id == request.Id && row.State == VerificationEntry.Pending)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.State, VerificationEntry.Approved)
                            .SetProperty(row => row.FinishedUtc, now),
                    ct
                ) == 1;
        if (!mine)
        {
            throw Ended;
        }
        var old = await db.Phones.SingleOrDefaultAsync(row => row.RevokedUtc == null, ct);
        // The same phone again keeps what its owner chose. On another phone each choice is made anew.
        var same = old != null && old.Digest == request.Digest && old.Provider == request.Provider;
        if (old != null)
        {
            old.RevokedUtc = now;
            old.Version++;
            old.UpdatedUtc = now;
            await db.SaveChangesAsync(ct);
            if (!same)
            {
                if (await store.Current(db, ct) is { } route)
                {
                    await consents.End(db, route.Line, old.Digest, ct);
                }
                await orders.Cancel(
                    db,
                    new(Recipient: old.Digest),
                    MessageStates.Cancelled,
                    "phone_changed",
                    ct
                );
            }
        }
        var id = Guid.NewGuid();
        db.Phones.Add(
            new()
            {
                Id = id,
                UserId = db.UserScope,
                Provider = request.Provider,
                Number = key.SealPhone(id, number),
                Digest = request.Digest,
                SenderName = key.SealSender(id, old == null ? "" : key.OpenSender(old.Id, old.SenderName)),
                Zone = old?.Zone ?? zone.Id,
                QuietFrom = old?.QuietFrom ?? QuietFrom,
                QuietTo = old?.QuietTo ?? QuietTo,
                DayMinute = old?.DayMinute ?? DayMinute,
                LeadMinutes = old?.LeadMinutes ?? Lead,
                Reminders = same && old!.Reminders,
                Commands = same && old!.Commands,
                Forwarding = same && old!.Forwarding,
                Previews = same && old!.Previews,
                PausedUtc = same ? old!.PausedUtc : null,
                VerifiedUtc = now,
                Version = 1,
                CreatedUtc = now,
                UpdatedUtc = now,
            }
        );
        await db.SaveChangesAsync(ct);
        await db
            .Reminders.Where(row => row.State == ReminderEntry.Active)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.CheckUtc, now), ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            "sms_phone_connect",
            "Phone for text messages",
            old == null ? "None" : "Connected",
            same ? "Verified again"
                : old == null ? "Connected"
                : "Another phone connected"
        );
    }

    private static ApiErrorException Ended => new("sms_verification_ended", 409);
}
