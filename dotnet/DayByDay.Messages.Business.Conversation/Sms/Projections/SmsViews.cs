using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Projections;

// What only text messages have: the phone of the user, the people they text and what allows a message to each of them.
internal sealed class SmsViews(SmsStore store, SmsPolicy policy)
{
    // How the planner names a text as the source of a task or event. Only what somebody wrote to the user is one.
    public static MessageOriginDto? Origin(MessageEntry row) =>
        row.Direction == MessageEntry.In ? new(MessageHistory.Source, row.Id.ToString("N")) : null;

    // The participants with what allows a message to each of them from the present number.
    public async Task<MessageParticipantDto[]> Participants(
        MessagesDbContext db,
        UserKey key,
        SmsStore.Route? route,
        CancellationToken ct
    )
    {
        var rows = await db
            .Participants.AsNoTracking()
            .Where(row => row.Channel == MessageChannels.Sms && row.RemovedUtc == null)
            .ToArrayAsync(ct);
        var phones = rows.Select(row => row.Digest).ToArray();
        // The latest record for the present number, and the latest word of the person for any number.
        var consents = new Dictionary<string, ConsentEntry>(StringComparer.Ordinal);
        var words = new Dictionary<string, ConsentEntry>(StringComparer.Ordinal);
        var optOuts = new Dictionary<string, (DateTimeOffset Last, bool Active)>(StringComparer.Ordinal);
        var responsible = false;
        foreach (
            var row in await db
                .Consents.AsNoTracking()
                .Where(row => row.Purpose == SmsPurposes.Appointments && phones.Contains(row.Recipient))
                .OrderBy(row => row.RecordedUtc)
                .ThenBy(row => row.Id)
                .ToArrayAsync(ct)
        )
        {
            if (row.LineId == route?.Line.Id && row.Generation == route?.Line.Generation)
            {
                consents[row.Recipient] = row;
            }
            if (ConsentRules.IsOwnWord(row))
            {
                words[row.Recipient] = row;
            }
        }
        if (route != null)
        {
            var line = route.Line;
            responsible = policy.ResponsibilityOn && await store.ResponsibleSince(db, line, ct) != null;
            foreach (
                var row in await db
                    .Suppressions.AsNoTracking()
                    .Where(row =>
                        row.Provider == line.Provider
                        && row.ServiceSid == line.ServiceSid
                        && phones.Contains(row.Recipient)
                    )
                    .OrderBy(row => row.CreatedUtc)
                    .ToArrayAsync(ct)
            )
            {
                optOuts[row.Recipient] = (row.CreatedUtc, row.LiftedUtc == null);
            }
        }
        return
        [
            .. rows.Select(row =>
                {
                    var consent = consents.GetValueOrDefault(row.Digest);
                    var optedOut = optOuts.TryGetValue(row.Digest, out var optOut);
                    var permission = ConsentRules.Decide(
                        consent,
                        words.GetValueOrDefault(row.Digest),
                        optedOut ? optOut.Last : null,
                        responsible
                    );
                    return new MessageParticipantDto(
                        row.Id,
                        row.Channel,
                        key.OpenName(row.Id, row.Name),
                        MessageViews.Label(key, row, store.ForUser),
                        PhoneRules.Mask(key.OpenAddress(row.Id, row.Address)),
                        row.Language,
                        permission == Permission.Consent,
                        permission == Permission.Responsibility,
                        permission == Permission.Declined,
                        optedOut && optOut.Active,
                        row.BlockedUtc != null,
                        consent == null ? null : Consent(key, consent),
                        row.Version
                    );
                })
                // Somebody without a name comes after the names.
                .OrderBy(row => row.Name.Length == 0)
                .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(row => row.MaskedNumber, StringComparer.Ordinal)
                .ThenBy(row => row.Id),
        ];
    }

    public static SmsConsentDto Consent(UserKey key, ConsentEntry row) =>
        new(
            row.Id,
            row.Purpose,
            row.Granted,
            row.Method,
            key.OpenEvidence(row.Id, row.Evidence),
            row.Notice,
            row.ObtainedUtc,
            row.RecordedUtc
        );

    public static SmsPhoneDto Phone(
        UserKey key,
        PhoneEntry row,
        DateTimeOffset? responsibleSince,
        bool suppressed
    ) =>
        new(
            PhoneRules.Mask(key.OpenPhone(row.Id, row.Number)),
            row.VerifiedUtc,
            row.Zone,
            ClockRules.Write(row.QuietFrom),
            ClockRules.Write(row.QuietTo),
            row.LeadMinutes,
            ClockRules.Write(row.DayMinute),
            key.OpenSender(row.Id, row.SenderName),
            row.Reminders,
            row.Commands,
            row.Forwarding,
            row.Previews,
            responsibleSince,
            row.PausedUtc != null,
            suppressed,
            row.Version
        );
}
