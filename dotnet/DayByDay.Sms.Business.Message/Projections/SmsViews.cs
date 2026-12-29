using System.Text.Json;
using DayByDay.Models.Planning.Dtos.Planner;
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

// Opens rows with the key of their user and gives them the form that a page and an assistant see, with the phones masked. The
// number of somebody without a name is whole on the page, because the user has to know who wrote. An assistant gets neither
// that nor a text with a code.
internal sealed class SmsViews(SmsStore store, SmsPolicy policy, SmsItems items)
{
    private const int MaxLastText = 160;

    private bool ForUser => store.Source == "web";

    public async Task<SmsMessageDto[]> Messages(
        SmsDbContext db,
        UserKey key,
        IReadOnlyList<MessageEntry> rows,
        CancellationToken ct
    )
    {
        var names = await Names(db, key, [.. rows.Select(row => row.ParticipantId)], ct);
        var effects = await Effects(key, rows, ct);
        return
        [
            .. rows.Select(row => new SmsMessageDto(
                row.Id,
                row.ConversationId,
                row.Direction,
                row.Leg,
                Name(names, row.ParticipantId),
                row.Kind,
                Text(key, row.Id, row.Body, row.Direction, row.Kind),
                row.State,
                row.Reason,
                row.Segments,
                row.Currency,
                row.EstimateMicros,
                row.PriceMicros,
                row.Source,
                row.Agent,
                row.NeedsReview,
                effects.GetValueOrDefault(row.Id),
                row.Version,
                row.CreatedUtc,
                row.AcceptedUtc,
                row.DeliveredUtc
            )),
        ];
    }

    // The words of a message as this reader may see them. A notice repeats what a person wrote.
    public string Text(UserKey key, Guid id, string body, string direction, string kind)
    {
        var text = key.OpenBody(id, body);
        return ForUser || (direction == MessageEntry.Out && kind != MessageEntry.Notification)
            ? text
            : CodeRules.Hide(text);
    }

    // What OpenAI suggested because of this message, or null.
    public static SortingRules.Proposal? Proposal(UserKey key, MessageEntry row) =>
        row.Proposal == null
            ? null
            : JsonSerializer.Deserialize<SortingRules.Proposal>(key.OpenProposal(row.Id, row.Proposal));

    private async Task<Dictionary<Guid, SmsEffectDto>> Effects(
        UserKey key,
        IReadOnlyList<MessageEntry> rows,
        CancellationToken ct
    )
    {
        var named = rows.Where(row => row.Effect != null).ToArray();
        var titles = await items.Titles(named.Select(row => (row.ItemKind!, row.ItemId!)), ct);
        var effects = new Dictionary<Guid, SmsEffectDto>();
        foreach (var row in named)
        {
            var item = titles.GetValueOrDefault((row.ItemKind!, row.ItemId!));
            var effect = new SmsEffectDto(
                row.Effect!,
                row.ItemKind!,
                row.ItemId!,
                item?.Title,
                item?.StartUtc,
                item?.EndUtc,
                item?.Date,
                null,
                null
            );
            effects[row.Id] =
                Proposal(key, row) is { } change
                && await items.Find(row.ItemKind, row.ItemId, ct) is { } record
                    ? Suggested(effect, change, record)
                    : effect;
        }
        return effects;
    }

    // Somebody can make the change in DayByDay instead. Then nothing waits for a decision any more.
    private static SmsEffectDto Suggested(SmsEffectDto effect, SortingRules.Proposal change, SmsItem item) =>
        change.IsMet(item)
            ? effect with
            {
                Outcome = MessageEntry.Applied,
            }
            : effect with
            {
                Location = item.Location,
                Change = new(
                    item.Version,
                    change.StartUtc,
                    change.EndUtc,
                    change.Date,
                    change.Location,
                    change.Note
                ),
            };

    public async Task<SmsThreadSummaryDto[]> Threads(
        SmsDbContext db,
        UserKey key,
        IReadOnlyList<ConversationEntry> rows,
        CancellationToken ct
    )
    {
        var ids = rows.Select(row => row.Id).ToArray();
        // What the two people said comes before the notices about it to the user's own phone, and what the user wrote before
        // the answer of DayByDay to it.
        var last = await db
            .Messages.AsNoTracking()
            .Where(row => row.ConversationId != null && ids.Contains(row.ConversationId.Value))
            .GroupBy(row => row.ConversationId!.Value)
            .Select(group =>
                group
                    .OrderByDescending(row => row.Leg == MessageEntry.Participant)
                    .ThenBy(row => row.Kind == MessageEntry.Result)
                    .ThenByDescending(row => row.CreatedUtc)
                    .ThenByDescending(row => row.Id)
                    .First()
            )
            .ToArrayAsync(ct);
        var names = await Names(db, key, [.. rows.Select(row => row.ParticipantId)], ct);
        var titles = await Titles(rows, ct);
        var linked = await items.Linked(db, ids, ct);
        var newest = last.ToDictionary(row => row.ConversationId!.Value);
        return
        [
            .. rows.Select(row =>
            {
                var found = newest.TryGetValue(row.Id, out var message);
                var item = titles.GetValueOrDefault(row.Id);
                return new SmsThreadSummaryDto(
                    row.Id,
                    row.Kind,
                    row.ItemKind,
                    row.ItemId,
                    row.ItemKind == null ? null : item?.Title ?? key.OpenTitle(row.Id, row.Title),
                    item == null && row.ItemKind != null,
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
                    found
                        ? Short(Text(key, message!.Id, message.Body, message.Direction, message.Kind))
                        : null,
                    found ? message!.State : null,
                    row.UpdatedUtc
                );
            }),
        ];
    }

    // The items with which these conversations began, as they are now, by conversation. A deleted one is missing.
    public async Task<Dictionary<Guid, RecordSummaryDto>> Titles(
        IReadOnlyList<ConversationEntry> rows,
        CancellationToken ct
    )
    {
        var about = rows.Where(row => row.ItemKind != null).ToArray();
        var titles = await items.Titles(about.Select(row => (row.ItemKind!, row.ItemId!)), ct);
        return about
            .Where(row => titles.ContainsKey((row.ItemKind!, row.ItemId!)))
            .ToDictionary(row => row.Id, row => titles[(row.ItemKind!, row.ItemId!)]);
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
                        Label(key, row),
                        PhoneRules.Mask(key.OpenNumber(row.Id, row.Number)),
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
            row.Reading,
            row.Sorting,
            responsibleSince,
            row.PausedUtc != null,
            suppressed,
            row.Version
        );

    // The name of a person, or their number when nobody gave one.
    public string Label(UserKey key, ParticipantEntry row) =>
        ParticipantRules.Label(key.OpenName(row.Id, row.Name), key.OpenNumber(row.Id, row.Number), ForUser);

    // The whole number of the person in a conversation, or null when an assistant asks or it is gone.
    public async Task<string?> Number(
        SmsDbContext db,
        UserKey key,
        ConversationEntry thread,
        CancellationToken ct
    ) =>
        ForUser
        && await db
            .Participants.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == thread.ParticipantId, ct)
            is { Number.Length: > 0 } person
            ? PhoneRules.Show(key.OpenNumber(person.Id, person.Number))
            : null;

    // A person who left the list long ago has neither a name nor a number any more.
    private Task<Dictionary<Guid, string>> Names(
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
