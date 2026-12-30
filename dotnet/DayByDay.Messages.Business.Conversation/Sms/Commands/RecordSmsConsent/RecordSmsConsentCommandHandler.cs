using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsConsent;

// Keeps how and when a participant agreed in writing, or that they withdrew. The record names the number that writes, so
// it says nothing about another one. Nobody can agree for a person who opted out by text message.
internal sealed class RecordSmsConsentCommandHandler(
    SmsStore store,
    MessageOrders orders,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<RecordSmsConsentCommand, Guid>
{
    private static readonly TimeSpan Oldest = TimeSpan.FromDays(3_653);

    public async Task<Guid> Handle(RecordSmsConsentCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var now = clock.GetUtcNow();
        // People agree in writing, and withdraw in any way they like.
        var written = request.Method is ConsentEntry.Form or ConsentEntry.Email or ConsentEntry.Message;
        if (!written && (request.Granted || request.Method != ConsentEntry.Spoken))
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "method",
                "Use form, email or message, or spoken for a withdrawal."
            );
        }
        if (request.ObtainedUtc > now.AddMinutes(5) || request.ObtainedUtc < now - Oldest)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "obtainedUtc",
                "Use the time when they agreed."
            );
        }
        var evidence = TextRules.Clean(request.Evidence);
        if (evidence.Length > SmsLimits.MaxEvidence || (request.Granted && evidence.Length == 0))
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "evidence",
                $"Say where the record is, in at most {SmsLimits.MaxEvidence} characters."
            );
        }
        SmsConsents.CheckNotice(request.NoticeVersion);
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var participant = await db
            .Participants.AsNoTracking()
            .SingleOrDefaultAsync(
                row =>
                    row.Id == command.ParticipantId
                    && row.Channel == MessageChannels.Sms
                    && row.RemovedUtc == null,
                ct
            )
            ?? throw new ApiErrorException("message_participant_missing", 404);
        var route = await store.Current(db, ct) ?? throw new ApiErrorException("sms_number_required", 409);
        if (request.Granted)
        {
            if (await store.Suppressed(db, route.Line, participant.Digest, ct))
            {
                throw new ApiErrorException("sms_opted_out", 409);
            }
            if (request.ObtainedUtc <= await store.LastOptOut(db, route.Line, participant.Digest, ct))
            {
                throw ApiErrorException.Rejected(
                    "invalid_message",
                    "obtainedUtc",
                    "This person opted out later. Use a consent that they gave afterwards."
                );
            }
        }
        var id = Guid.NewGuid();
        db.Consents.Add(
            new()
            {
                Id = id,
                UserId = db.UserScope,
                ParticipantId = participant.Id,
                Recipient = participant.Digest,
                LineId = route.Line.Id,
                Generation = route.Line.Generation,
                Purpose = SmsPurposes.Appointments,
                Granted = request.Granted,
                Method = request.Method,
                Evidence = key.SealEvidence(id, evidence),
                Notice = SmsNotice.Version,
                ObtainedUtc = request.ObtainedUtc.ToUniversalTime(),
                RecordedUtc = now,
            }
        );
        await db.SaveChangesAsync(ct);
        if (!request.Granted)
        {
            await orders.Cancel(
                db,
                new(Recipient: participant.Digest),
                MessageStates.Suppressed,
                "no_consent",
                ct
            );
        }
        await transaction.CommitAsync(ct);
        await history.Record(
            "sms_consent_record",
            "Consent of a participant",
            null,
            request.Granted ? $"Given by {request.Method}" : $"Withdrawn by {request.Method}"
        );
        return id;
    }
}
