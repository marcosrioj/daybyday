using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Projections;

// Opens rows with the key of their user and gives them the form that a page and an assistant see: phones masked and codes
// hidden.
internal sealed class SmsViews(SmsStore store, SmsPolicy policy, ICurrentUser user)
{
    private const string Hidden = "\u2022\u2022\u2022\u2022\u2022\u2022";
    private const int MaxLastText = 160;

    public async Task<SmsMessageDto[]> Messages(
        SmsDbContext db,
        UserKey key,
        IReadOnlyList<MessageEntry> rows,
        CancellationToken ct
    )
    {
        var texts = await Show(db, [.. rows.Select(row => key.OpenBody(row.Id, row.Body))], ct);
        var names = await Names(db, key, [.. rows.Select(row => row.ParticipantId)], ct);
        return
        [
            .. rows.Select(
                (row, index) =>
                    new SmsMessageDto(
                        row.Id,
                        row.ConversationId,
                        row.Direction,
                        row.Leg,
                        Name(names, row.ParticipantId),
                        row.Kind,
                        texts[index],
                        row.State,
                        row.Reason,
                        row.Segments,
                        row.Currency,
                        row.EstimateMicros,
                        row.PriceMicros,
                        row.Source,
                        row.Agent,
                        row.NeedsReview,
                        row.Version,
                        row.CreatedUtc,
                        row.AcceptedUtc,
                        row.DeliveredUtc
                    )
            ),
        ];
    }

    public async Task<SmsThreadSummaryDto[]> Threads(
        SmsDbContext db,
        UserKey key,
        IReadOnlyList<ConversationEntry> rows,
        CancellationToken ct
    )
    {
        var ids = rows.Select(row => row.Id).ToArray();
        // What the two people said comes before the notices about it to the user's own phone.
        var last = await db
            .Messages.AsNoTracking()
            .Where(row => row.ConversationId != null && ids.Contains(row.ConversationId.Value))
            .GroupBy(row => row.ConversationId!.Value)
            .Select(group =>
                group
                    .OrderByDescending(row => row.Leg == MessageEntry.Participant)
                    .ThenByDescending(row => row.CreatedUtc)
                    .ThenByDescending(row => row.Id)
                    .First()
            )
            .ToArrayAsync(ct);
        var names = await Names(db, key, [.. rows.Select(row => row.ParticipantId)], ct);
        var texts = await Show(db, [.. last.Select(row => key.OpenBody(row.Id, row.Body))], ct);
        var newest = last.Select((row, index) => (row, text: texts[index]))
            .ToDictionary(pair => pair.row.ConversationId!.Value);
        return
        [
            .. rows.Select(row =>
            {
                var found = newest.TryGetValue(row.Id, out var message);
                return new SmsThreadSummaryDto(
                    row.Id,
                    row.Kind,
                    row.ItemKind,
                    row.ItemId,
                    key.OpenTitle(row.Id, row.Title),
                    row.StartUtc,
                    row.ParticipantId,
                    Name(names, row.ParticipantId),
                    row.State,
                    row.ConfirmedUtc,
                    row.NeedsReview,
                    row.Unread,
                    found ? Short(message.text) : null,
                    found ? message.row.State : null,
                    row.UpdatedUtc
                );
            }),
        ];
    }

    // The participants with what each of them agreed to for the present number.
    public async Task<SmsParticipantDto[]> Participants(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route? route,
        CancellationToken ct
    )
    {
        var rows = await db.Participants.AsNoTracking().Where(row => row.RemovedUtc == null).ToArrayAsync(ct);
        var phones = rows.Select(row => row.Digest).ToArray();
        var consents = new Dictionary<string, ConsentEntry>(StringComparer.Ordinal);
        var optOuts = new Dictionary<string, (DateTimeOffset Last, bool Active)>(StringComparer.Ordinal);
        if (route != null)
        {
            var line = route.Line;
            foreach (
                var row in await db
                    .Consents.AsNoTracking()
                    .Where(row =>
                        row.Purpose == SmsPurposes.Appointments
                        && row.LineId == line.Id
                        && row.Generation == line.Generation
                        && phones.Contains(row.Recipient)
                    )
                    .OrderBy(row => row.RecordedUtc)
                    .ThenBy(row => row.Id)
                    .ToArrayAsync(ct)
            )
            {
                // The latest one stays.
                consents[row.Recipient] = row;
            }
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
                    var suppressed = optedOut && optOut.Active;
                    return new SmsParticipantDto(
                        row.Id,
                        key.OpenName(row.Id, row.Name),
                        PhoneRules.Mask(key.OpenNumber(row.Id, row.Number)),
                        row.Language,
                        !suppressed && ConsentRules.Covers(consent, optedOut ? optOut.Last : null),
                        suppressed,
                        consent == null ? null : Consent(key, consent),
                        row.Version
                    );
                })
                .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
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

    public static SmsPhoneDto Phone(UserKey key, PhoneEntry row, bool suppressed) =>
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
            row.PausedUtc != null,
            suppressed,
            row.Version
        );

    // The texts as they are shown. The user tries every reply in simulation, where they need the codes. No assistant gets one.
    public Task<string[]> Show(SmsDbContext db, string[] texts, CancellationToken ct) =>
        policy.Simulated && user.Agent == null
            ? Task.FromResult(texts)
            : SmsCodes.Hide(store, db, texts, Hidden, ct);

    // A person who was removed long ago has no name any more.
    private static Task<Dictionary<Guid, string>> Names(
        SmsDbContext db,
        UserKey key,
        Guid?[] people,
        CancellationToken ct
    ) =>
        db
            .Participants.AsNoTracking()
            .Where(row => people.Contains(row.Id) && row.Name != "")
            .ToDictionaryAsync(row => row.Id, row => key.OpenName(row.Id, row.Name), ct);

    private static string? Name(Dictionary<Guid, string> names, Guid? person) =>
        person is { } id ? names.GetValueOrDefault(id) : null;

    private static string Short(string text) =>
        text.Length <= MaxLastText ? text : text[..(MaxLastText - 3)] + "...";
}
