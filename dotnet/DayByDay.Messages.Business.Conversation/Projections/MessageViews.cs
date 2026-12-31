using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Projections;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Projections;

// Opens rows with the key of their user and gives them the form that a page and an assistant see, with the phones masked. The
// number of somebody without a name is whole on the page, because the user has to know who wrote. An assistant gets neither
// that nor a text message with a code. An email has no such cover here, because the permission to read email opens the
// mailbox itself.
internal sealed class MessageViews(MessageStore store, PlannerItems items, EmailViews emails)
{
    private const int MaxLastText = 160;

    // Whole gives the full text of an email, for one that is read by itself.
    public async Task<MessageDto[]> Messages(
        MessagesDbContext db,
        UserKey key,
        IReadOnlyList<MessageEntry> rows,
        CancellationToken ct,
        bool whole = false
    )
    {
        var ids = rows.Select(row => row.Id).ToArray();
        var names = await Names(db, key, [.. rows.Select(row => row.ParticipantId)], ct);
        var effects = await Effects(key, rows, ct);
        var written = await emails.Of(db, key, rows, whole, ct);
        var steps = (
            await db.Outcomes.AsNoTracking().Where(row => ids.Contains(row.MessageId)).ToArrayAsync(ct)
        ).ToLookup(row => row.MessageId);
        return
        [
            .. rows.Select(row =>
            {
                var email = written.GetValueOrDefault(row.Id);
                return new MessageDto(
                    row.Id,
                    row.ConversationId,
                    row.Channel,
                    row.ParentId,
                    row.Direction,
                    row.Leg,
                    Name(names, row.ParticipantId),
                    row.Kind,
                    email?.Text ?? Text(key, row.Id, row.Channel, row.Body, row.Direction, row.Kind),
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
                    [.. steps[row.Id].OrderBy(step => step.StartedUtc).Select(Outcome)],
                    email?.Email,
                    row.Channel == MessageChannels.Sms ? SmsViews.Origin(row) : email?.Origin,
                    row.Version,
                    row.CreatedUtc,
                    row.AcceptedUtc,
                    row.DeliveredUtc
                );
            }),
        ];
    }

    internal static MessageOutcomeDto Outcome(OutcomeEntry row) =>
        new(
            row.Stage,
            row.Status,
            row.Actor,
            row.Agent,
            row.Reason,
            row.ItemKind,
            row.ItemId,
            row.StartedUtc,
            row.FinishedUtc
        )
        {
            PromptVersion = row.Prompt,
        };

    // The words of a message as this reader may see them. A notice repeats what a person wrote.
    public string Text(UserKey key, Guid id, string channel, string body, string direction, string kind)
    {
        var text = key.OpenBody(id, body);
        return
            store.ForUser
            || channel == MessageChannels.Email
            || (direction == MessageEntry.Out && kind != MessageEntry.Notification)
            ? text
            : CodeRules.Hide(text);
    }

    // What OpenAI suggested because of this message, or null.
    public static SortingRules.Proposal? Proposal(UserKey key, MessageEntry row) =>
        row.Proposal == null
            ? null
            : JsonSerializer.Deserialize<SortingRules.Proposal>(key.OpenProposal(row.Id, row.Proposal));

    // The new record that waits for the user's yes, or null.
    public static SortingRules.Offer? Offer(UserKey key, MessageEntry row) =>
        row.Proposal == null
            ? null
            : JsonSerializer.Deserialize<SortingRules.Offer>(key.OpenProposal(row.Id, row.Proposal));

    private async Task<Dictionary<Guid, MessageEffectDto>> Effects(
        UserKey key,
        IReadOnlyList<MessageEntry> rows,
        CancellationToken ct
    )
    {
        var named = rows.Where(row => row.Effect != null).ToArray();
        var titles = await items.Titles(
            named.Where(row => row.ItemId != null).Select(row => (row.ItemKind!, row.ItemId!)),
            ct
        );
        var effects = new Dictionary<Guid, MessageEffectDto>();
        foreach (var row in named)
        {
            if (row.Effect == MessageEntry.Offered && Offer(key, row) is { } offer)
            {
                effects[row.Id] = Offered(offer);
                continue;
            }
            var item = row.ItemId == null ? null : titles.GetValueOrDefault((row.ItemKind!, row.ItemId));
            var effect = new MessageEffectDto(
                row.Effect!,
                row.ItemKind,
                row.ItemId,
                item?.Title,
                item?.StartUtc,
                item?.EndUtc,
                item?.Date,
                null,
                null
            );
            effects[row.Id] =
                row.Effect == MessageEntry.Suggested
                && Proposal(key, row) is { } change
                && await items.Find(row.ItemKind, row.ItemId, ct) is { } record
                    ? Suggested(effect, change, record)
                    : effect;
        }
        return effects;
    }

    private static MessageEffectDto Offered(SortingRules.Offer offer) =>
        new(
            MessageEntry.Offered,
            offer.Kind,
            null,
            offer.Title,
            offer.StartUtc,
            offer.EndUtc,
            offer.Date,
            offer.Location,
            null,
            new(
                offer.Title,
                offer.Notes,
                offer.StartUtc,
                offer.EndUtc,
                offer.Date,
                offer.Location,
                offer.Zone
            )
        );

    // Somebody can make the change in DayByDay instead. Then nothing waits for a decision any more.
    private static MessageEffectDto Suggested(
        MessageEffectDto effect,
        SortingRules.Proposal change,
        PlannerItem item
    ) =>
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

    public async Task<MessageThreadSummaryDto[]> Threads(
        MessagesDbContext db,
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
        var written = await emails.Of(db, key, last, whole: false, ct);
        var accounts = await MessageAccounts.Of(db, key, rows, ct);
        var people = await People(db, key, rows, ct);
        var titles = await Titles(rows, ct);
        var linked = await items.Linked(db, ids, ct);
        var newest = last.ToDictionary(row => row.ConversationId!.Value);
        return
        [
            .. rows.Select(row =>
            {
                var message = newest.GetValueOrDefault(row.Id);
                var email = message == null ? null : written.GetValueOrDefault(message.Id);
                var item = titles.GetValueOrDefault(row.Id);
                var own = key.OpenTitle(row.Id, row.Title);
                var isEmail = row.Channel == MessageChannels.Email;
                var links = isEmail && item != null ? linked[row.Id].Prepend(item) : linked[row.Id];
                var names = people[row.Id].ToArray();
                return new MessageThreadSummaryDto(
                    row.Id,
                    row.Channel,
                    accounts.GetValueOrDefault(row.Id),
                    row.Kind,
                    row.ItemKind,
                    row.ItemId,
                    isEmail ? (own.Length > 0 ? own : null)
                        : row.ItemKind == null ? null
                        : item?.Title ?? own,
                    item == null && row.ItemKind != null,
                    item == null ? row.StartUtc : item.StartUtc,
                    item?.Date,
                    [
                        .. links.Select(link => new MessageLinkDto(
                            link.Kind,
                            link.Id,
                            link.Title,
                            link.StartUtc,
                            link.Date
                        )),
                    ],
                    row.ParticipantId,
                    names.FirstOrDefault(person => person.Id == row.ParticipantId)?.Name
                        // A system that writes is on no list of people.
                        ?? (email?.Email.From is { Length: > 0 } from ? EmailReading.Writer(from) : null),
                    names,
                    row.State,
                    row.IntroducedUtc,
                    row.ConfirmedUtc,
                    row.NeedsReview,
                    row.Unread,
                    message == null || email is { Email.Kept: false }
                        ? null
                        : TextRules.Short(
                            email?.Text
                                ?? Text(
                                    key,
                                    message.Id,
                                    message.Channel,
                                    message.Body,
                                    message.Direction,
                                    message.Kind
                                ),
                            MaxLastText
                        ),
                    message?.State,
                    row.LastUtc,
                    row.UpdatedUtc
                );
            }),
        ];
    }

    // The items that these conversations are about, as they are now, by conversation. A deleted one is missing.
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

    // Everybody in each conversation, in the order in which they joined it.
    private async Task<ILookup<Guid, MessagePersonDto>> People(
        MessagesDbContext db,
        UserKey key,
        IReadOnlyList<ConversationEntry> rows,
        CancellationToken ct
    )
    {
        var ids = rows.Where(row => row.Channel == MessageChannels.Email).Select(row => row.Id).ToArray();
        var members =
            ids.Length == 0
                ? []
                : await db
                    .Members.AsNoTracking()
                    .Where(row => ids.Contains(row.ConversationId))
                    .OrderBy(row => row.CreatedUtc)
                    .ThenBy(row => row.ParticipantId)
                    .ToArrayAsync(ct);
        var pairs = rows.Where(row => row.ParticipantId != null)
            .Select(row => (Thread: row.Id, Person: row.ParticipantId!.Value))
            .Concat(members.Select(row => (Thread: row.ConversationId, Person: row.ParticipantId)))
            .Distinct()
            .ToArray();
        var named = pairs.Select(pair => pair.Person).Distinct().ToArray();
        var people = await db
            .Participants.AsNoTracking()
            .Where(row => named.Contains(row.Id) && row.Address != "")
            .ToDictionaryAsync(row => row.Id, row => Person(key, row), ct);
        return pairs
            .Where(pair => people.ContainsKey(pair.Person))
            .ToLookup(pair => pair.Thread, pair => people[pair.Person]);
    }

    public MessagePersonDto Person(UserKey key, ParticipantEntry row)
    {
        var address = key.OpenAddress(row.Id, row.Address);
        return new(
            row.Id,
            row.Channel,
            Label(key, row),
            ParticipantRules.Address(row.Channel, address, whole: false),
            row.BlockedUtc != null
        );
    }

    // Saved drafts for a list, on both channels.
    public async Task<MessageDraftSummaryDto[]> Drafts(
        MessagesDbContext db,
        UserKey key,
        IReadOnlyList<MessageEntry> rows,
        CancellationToken ct
    )
    {
        var ids = rows.Select(row => row.ConversationId).OfType<Guid>().Distinct().ToArray();
        var threads = await db
            .Conversations.AsNoTracking()
            .Where(row => ids.Contains(row.Id))
            .ToArrayAsync(ct);
        var accounts = await MessageAccounts.Of(db, key, threads, ct);
        var names = await Names(db, key, [.. rows.Select(row => row.ParticipantId)], ct);
        var written = await emails.Of(db, key, rows, whole: false, ct);
        return
        [
            .. rows.Select(row =>
            {
                var email = written.GetValueOrDefault(row.Id);
                return new MessageDraftSummaryDto(
                    row.Id,
                    row.ConversationId!.Value,
                    row.Channel,
                    accounts.GetValueOrDefault(row.ConversationId.Value),
                    email?.Email.Subject,
                    Name(names, row.ParticipantId) ?? email?.Email.To.FirstOrDefault(),
                    TextRules.Short(email?.Text ?? key.OpenBody(row.Id, row.Body), MaxLastText),
                    row.NeedsReview,
                    row.Version,
                    row.UpdatedUtc
                );
            }),
        ];
    }

    // The name of a person, or their number or address when nobody gave one. Whole shows all of a number.
    public static string Label(UserKey key, ParticipantEntry row, bool whole)
    {
        var name = key.OpenName(row.Id, row.Name);
        var address = key.OpenAddress(row.Id, row.Address);
        return ParticipantRules.Label(row.Channel, name, address, whole);
    }

    public string Label(UserKey key, ParticipantEntry row) => Label(key, row, store.ForUser);

    // The whole number of the person in a text conversation, or null when an assistant asks or it is gone.
    public async Task<string?> Number(
        MessagesDbContext db,
        UserKey key,
        ConversationEntry thread,
        CancellationToken ct
    ) =>
        store.ForUser
        && thread.Channel == MessageChannels.Sms
        && await db
            .Participants.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == thread.ParticipantId, ct)
            is { Address.Length: > 0 } person
            ? ParticipantRules.Address(
                person.Channel,
                key.OpenAddress(person.Id, person.Address),
                whole: true
            )
            : null;

    // A person who left the list long ago has neither a name nor a number any more.
    private Task<Dictionary<Guid, string>> Names(
        MessagesDbContext db,
        UserKey key,
        Guid?[] people,
        CancellationToken ct
    ) =>
        db
            .Participants.AsNoTracking()
            .Where(row => people.Contains(row.Id) && row.Address != "")
            .ToDictionaryAsync(row => row.Id, row => Label(key, row), ct);

    private static string? Name(Dictionary<Guid, string> names, Guid? person) =>
        person is { } id ? names.GetValueOrDefault(id) : null;
}
