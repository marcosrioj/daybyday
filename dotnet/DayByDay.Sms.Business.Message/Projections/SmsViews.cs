using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Projections;

// Opens rows with the key of their user and gives them the form that a page and an assistant see, with the phones masked.
internal sealed class SmsViews(SmsStore store, SmsPolicy policy, SmsItems items)
{
    private const int MaxLastText = 160;

    public async Task<SmsMessageDto[]> Messages(
        SmsDbContext db,
        UserKey key,
        IReadOnlyList<MessageEntry> rows,
        CancellationToken ct
    )
    {
        var names = await Names(db, key, [.. rows.Select(row => row.ParticipantId)], ct);
        return
        [
            .. rows.Select(row => new SmsMessageDto(
                row.Id,
                row.ConversationId,
                row.Direction,
                row.Leg,
                Name(names, row.ParticipantId),
                row.Kind,
                key.OpenBody(row.Id, row.Body),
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
            )),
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
        var titles = await items.Titles(rows.Select(row => (row.ItemKind, row.ItemId)), ct);
        var linked = await items.Linked(db, ids, ct);
        var newest = last.ToDictionary(row => row.ConversationId!.Value);
        return
        [
            .. rows.Select(row =>
            {
                var found = newest.TryGetValue(row.Id, out var message);
                var item = titles.GetValueOrDefault((row.ItemKind, row.ItemId));
                return new SmsThreadSummaryDto(
                    row.Id,
                    row.Kind,
                    row.ItemKind,
                    row.ItemId,
                    item?.Title ?? key.OpenTitle(row.Id, row.Title),
                    item == null,
                    item == null ? row.StartUtc : item.StartUtc,
                    item?.Date,
                    [
                        .. linked[row.Id]
                            .Select(link => new SmsLinkDto(
                                link.Kind,
                                link.Id,
                                link.Title,
                                link.StartUtc,
                                link.Date
                            )),
                    ],
                    row.ParticipantId,
                    Name(names, row.ParticipantId),
                    row.State,
                    row.IntroducedUtc,
                    row.ConfirmedUtc,
                    row.NeedsReview,
                    row.Unread,
                    found ? Short(key.OpenBody(message!.Id, message.Body)) : null,
                    found ? message!.State : null,
                    row.UpdatedUtc
                );
            }),
        ];
    }

    // The participants with what allows a message to each of them from the present number.
    public async Task<SmsParticipantDto[]> Participants(
        SmsDbContext db,
        UserKey key,
        SmsStore.Route? route,
        CancellationToken ct
    )
    {
        var rows = await db.Participants.AsNoTracking().Where(row => row.RemovedUtc == null).ToArrayAsync(ct);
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
                    return new SmsParticipantDto(
                        row.Id,
                        key.OpenName(row.Id, row.Name),
                        PhoneRules.Mask(key.OpenNumber(row.Id, row.Number)),
                        row.Language,
                        permission == Permission.Consent,
                        permission == Permission.Responsibility,
                        permission == Permission.Declined,
                        optedOut && optOut.Active,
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
            row.Reading,
            responsibleSince,
            row.PausedUtc != null,
            suppressed,
            row.Version
        );

    // The name of a person, or their masked number when the user gave none.
    public static string Label(UserKey key, ParticipantEntry row) =>
        ParticipantRules.Label(key.OpenName(row.Id, row.Name), key.OpenNumber(row.Id, row.Number));

    // A person who left the list long ago has neither a name nor a number any more.
    private static Task<Dictionary<Guid, string>> Names(
        SmsDbContext db,
        UserKey key,
        Guid?[] people,
        CancellationToken ct
    ) =>
        db
            .Participants.AsNoTracking()
            .Where(row => people.Contains(row.Id) && row.Number != "")
            .ToDictionaryAsync(row => row.Id, row => Label(key, row), ct);

    private static string? Name(Dictionary<Guid, string> names, Guid? person) =>
        person is { } id ? names.GetValueOrDefault(id) : null;

    private static string Short(string text) =>
        text.Length <= MaxLastText ? text : text[..(MaxLastText - 3)] + "...";
}
