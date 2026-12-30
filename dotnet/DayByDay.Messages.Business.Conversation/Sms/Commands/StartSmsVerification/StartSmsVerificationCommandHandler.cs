using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.StartSmsVerification;

// The person asks for one code on one number. The consent to that message is recorded apart from every other consent.
// Another number than the last connected one needs a recent sign-in, also after that one was disconnected, so that a session
// left open cannot move the reminders of a person to another phone.
internal sealed class StartSmsVerificationCommandHandler(
    SmsStore store,
    SmsPolicy policy,
    SmsNumbers numbers,
    SmsConsents consents,
    SmsVerifications verifications,
    ISmsCaller caller,
    TimeProvider clock
) : IRequestHandler<StartSmsVerificationCommand, Guid>
{
    public async Task<Guid> Handle(StartSmsVerificationCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (!request.Agreed)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "agreed",
                "Agree to one text message with a code."
            );
        }
        SmsConsents.CheckNotice(request.NoticeVersion);
        await using var db = await store.Open(ct);
        var number = await numbers.Read(db, request.Number, ct);
        var key = await store.Key(ct);
        var recipient = store.Digest(number);
        if (await store.Current(db, ct) == null)
        {
            throw new ApiErrorException("sms_number_required", 409);
        }
        // Their answers and the person's own ones would come from the same phone.
        if (await db.Participants.AnyAsync(row => row.RemovedUtc == null && row.Digest == recipient, ct))
        {
            throw new ApiErrorException("message_participant_exists", 409);
        }
        var last = await db
            .Phones.Where(row => row.Provider == policy.Provider)
            .OrderByDescending(row => row.VerifiedUtc)
            .Select(row => row.Digest)
            .FirstOrDefaultAsync(ct);
        if (last != null && last != recipient && !SignedInNow())
        {
            throw new ApiErrorException("sms_sign_in_again", 403);
        }
        var reference = await verifications.Send(db, number, ct);

        var now = clock.GetUtcNow();
        var id = Guid.NewGuid();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        await db
            .Verifications.Where(row => row.State == VerificationEntry.Pending)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, VerificationEntry.Replaced)
                        .SetProperty(row => row.FinishedUtc, now),
                ct
            );
        db.Verifications.Add(
            new()
            {
                Id = id,
                UserId = db.UserScope,
                Provider = policy.Provider!,
                Number = key.SealVerification(id, number),
                Digest = recipient,
                Reference = reference,
                State = VerificationEntry.Pending,
                Sends = 1,
                SentUtc = now,
                ExpiresUtc = now + VerificationRules.Life,
                CreatedUtc = now,
            }
        );
        consents.Choose(db, null, recipient, SmsPurposes.Verification, true);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return id;
    }

    private bool SignedInNow() => caller.SignedInUtc > clock.GetUtcNow() - VerificationRules.Fresh;
}
