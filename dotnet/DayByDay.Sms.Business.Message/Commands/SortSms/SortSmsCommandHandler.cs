using System.Text.Json;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Commands.LinkSmsThread;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Sms.Business.Message.Commands.SortSms;

// What OpenAI decides reaches the planner through the planner's own services, which record it and can undo it:
// 1. It adds a task or an event, unless the planner has it already. One text adds one record at most.
// 2. It links the conversation to the task or event that the text is about.
// 3. A change of something that exists is only kept as a suggestion. The owner applies it or not.
// Nothing is deleted and nobody else is written to. A text with a code of another person never reaches OpenAI. When it does
// not answer, the message stays as it is, and only the owner's own text waits for a review then.
internal sealed class SortSmsCommandHandler(
    SmsStore store,
    SmsItems items,
    SmsNotices notices,
    SmsLedger ledger,
    IOpenAiService openai,
    ITasksService tasks,
    ICalendarService calendar,
    ILookupDigest digest,
    ISender sender,
    ILogger<SortSmsCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<SortSmsCommand, bool>
{
    // Nobody can fill the planner or run up the cost of OpenAI by writing.
    private const int PerDay = 200;
    private const int SenderPerDay = 20;
    private const int Before = 4;

    // Everything about the text. Person is null for the owner's own.
    private sealed record Text(
        UserKey Key,
        MessageEntry Message,
        ConversationEntry Thread,
        ParticipantEntry? Person,
        TimeZoneInfo Zone,
        string Words
    );

    private sealed record Outcome(string Effect, SmsItem Item, SortingRules.Proposal? Change = null);

    public async Task<bool> Handle(SortSmsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        if (await Open(db, command.ReceiptId, ct) is not { } text)
        {
            return false;
        }
        Outcome? outcome = null;
        string? problem = null;
        try
        {
            (outcome, problem) = await Sort(db, text, ct);
        }
        catch (ApiErrorException error)
        {
            // A request that failed is not made again, because it may have cost something. The log names no text.
            logger.LogWarning("A text message was not sorted ({Reason}).", error.Message);
            problem = error.Message;
        }
        if (outcome == null && text.Person != null)
        {
            return false;
        }
        await Keep(db, command.ReceiptId, text, outcome, problem ?? "nothing_to_add", ct);
        if (outcome != null)
        {
            await Link(text.Thread.Id, outcome.Item, ct);
        }
        return outcome != null;
    }

    private async Task<Text?> Open(SmsDbContext db, Guid receipt, CancellationToken ct)
    {
        var message = await db
            .Messages.AsNoTracking()
            .SingleOrDefaultAsync(row => row.ReceiptId == receipt && row.Effect == null, ct);
        if (message?.ConversationId is not { } id || await store.Phone(db, ct) is not { Sorting: true } phone)
        {
            return null;
        }
        var key = await store.Key(ct);
        var words = key.OpenBody(message.Id, message.Body);
        if (words.Length == 0 || (message.Leg == MessageEntry.Participant && CodeRules.Has(words)))
        {
            return null;
        }
        return new(
            key,
            message,
            await db.Conversations.AsNoTracking().SingleAsync(row => row.Id == id, ct),
            await db
                .Participants.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == message.ParticipantId, ct),
            LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc,
            words
        );
    }

    // What the text means for the planner, already done as far as it needs no answer of the owner, or why nothing is.
    private async Task<(Outcome? Outcome, string? Problem)> Sort(
        SmsDbContext db,
        Text text,
        CancellationToken ct
    )
    {
        if ((await openai.Status(ct)).Sms.Problem is { } missing)
        {
            return (null, missing);
        }
        if (!await Allowed(text, ct))
        {
            return (null, "reading_limit");
        }
        var now = clock.GetUtcNow();
        var own = await Own(db, text.Thread, ct);
        var near = await items.Near(now, text.Zone, ct);
        var said = await Said(db, text, ct);
        var entries = SortingRules.Choose(own, near, said.Select(line => line.Text).Append(text.Words));
        var answer = await openai.Respond(
            SortingRules.Prompt(
                text.Words,
                text.Person == null ? null : text.Key.OpenName(text.Person.Id, text.Person.Name),
                entries,
                own.Select(item => (item.Kind, item.Id)).ToHashSet(),
                said,
                text.Message.CreatedUtc,
                text.Zone
            ),
            ct
        );
        var decision = SortingRules.Parse(
            answer,
            entries.Count,
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, text.Zone).DateTime)
        );
        switch (decision.Kind)
        {
            case SortingRules.Task or SortingRules.Event:
                return SortingRules.Repeated(decision, [.. own, .. near], text.Zone) is { } same
                    ? (Found(text, own, same), null)
                    : (new(MessageEntry.Created, await Create(decision, text, ct)), null);
            case SortingRules.Link or SortingRules.Change:
                var item = entries[decision.Entry!.Value - 1];
                return
                    decision.Kind == SortingRules.Change
                    && !item.ReadOnly
                    && SortingRules.Compare(decision, item, text.Zone) is { } change
                    ? (new(MessageEntry.Suggested, item, change), null)
                    : (Found(text, own, item), null);
            default:
                return (null, null);
        }
    }

    // Every message of a conversation with a person is about its items, so only another one is worth a word. The notes of the
    // owner are about different things.
    private static Outcome? Found(Text text, IReadOnlyList<SmsItem> own, SmsItem item) =>
        text.Person != null && own.Any(other => other.Kind == item.Kind && other.Id == item.Id)
            ? null
            : new(MessageEntry.Linked, item);

    private async Task<bool> Allowed(Text text, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return (
                text.Person == null
                || await ledger.Take(
                    "sorting_sender",
                    SmsDigests.Subject(digest, $"{store.UserId:N}:{text.Person.Digest}"),
                    SmsLedger.Day,
                    SenderPerDay,
                    now,
                    ct
                )
            ) && await ledger.Take("sorting", store.Subject, SmsLedger.Day, PerDay, now, ct);
    }

    // The items of the conversation: the one with which it began and those linked to it.
    private async Task<List<SmsItem>> Own(SmsDbContext db, ConversationEntry thread, CancellationToken ct)
    {
        var names = (await items.Linked(db, [thread.Id], ct))[thread.Id].Select(row => (row.Kind, row.Id));
        var found = new List<SmsItem>();
        foreach (var (kind, id) in names.Prepend((thread.ItemKind!, thread.ItemId!)))
        {
            if (await items.Find(kind, id, ct) is { } item)
            {
                found.Add(item);
            }
        }
        return found;
    }

    // The messages before this one, oldest first. The words of a code stay here.
    private static async Task<MatterRules.Line[]> Said(SmsDbContext db, Text text, CancellationToken ct)
    {
        var (message, leg) = (text.Message, text.Message.Leg);
        var rows = await db
            .Messages.AsNoTracking()
            .Where(row =>
                row.ConversationId == message.ConversationId
                && row.Leg == leg
                && row.Kind != MessageEntry.Result
                && row.Id != message.Id
                && row.CreatedUtc <= message.CreatedUtc
                && row.State != SmsStates.Draft
            )
            .OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.Id)
            .Take(Before)
            .ToArrayAsync(ct);
        return
        [
            .. rows.Reverse()
                .Select(row => new MatterRules.Line(
                    row.Direction == MessageEntry.Out || leg == MessageEntry.Owner,
                    CodeRules.Hide(text.Key.OpenBody(row.Id, row.Body))
                )),
        ];
    }

    // The message is the source, so the planner makes one record of it at most.
    private async Task<SmsItem> Create(SortingRules.Decision decision, Text text, CancellationToken ct)
    {
        var source = text.Message.Id.ToString("N");
        var notes = SortingRules.Description(decision);
        if (decision.Kind == SortingRules.Task)
        {
            var task = await tasks.Create(
                new(
                    "@default",
                    decision.Title,
                    notes,
                    decision.Date,
                    false,
                    Provider: SmsHistory.Source,
                    ExternalId: source
                ),
                ct
            );
            return await items.Get(ConversationEntry.Task, task, ct);
        }
        var slot = SortingRules.Slot(decision, text.Zone);
        var id = await calendar.Create(
            new(
                Guid.NewGuid().ToString("N"),
                decision.Title,
                notes,
                text.Zone.Id,
                slot == null ? decision.Date : null,
                StartUtc: slot?.Start,
                EndUtc: slot?.End,
                Location: decision.Location,
                Provider: SmsHistory.Source,
                ExternalId: source
            ),
            ct
        );
        return await items.Get(ConversationEntry.Event, id, ct);
    }

    // The message says what it did, or for the owner's own text why it did nothing. Their phone gets the same answer.
    private async Task Keep(
        SmsDbContext db,
        Guid receipt,
        Text text,
        Outcome? outcome,
        string problem,
        CancellationToken ct
    )
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var message = await db.Messages.SingleOrDefaultAsync(row => row.Id == text.Message.Id, ct);
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == text.Thread.Id, ct);
        if (message == null || thread == null)
        {
            return;
        }
        var now = clock.GetUtcNow();
        if (outcome == null)
        {
            message.Reason = problem;
        }
        else
        {
            message.Effect = outcome.Effect;
            message.ItemKind = outcome.Item.Kind;
            message.ItemId = outcome.Item.Id;
            message.Proposal =
                outcome.Change == null
                    ? null
                    : text.Key.SealProposal(message.Id, JsonSerializer.Serialize(outcome.Change));
        }
        if (outcome is not { Change: null })
        {
            message.NeedsReview = true;
            thread.NeedsReview = true;
        }
        message.Version++;
        message.UpdatedUtc = now;
        thread.Version++;
        if (text.Person == null && await store.Phone(db, ct) is { } phone)
        {
            await notices.Answer(
                db,
                text.Key,
                receipt,
                await store.Current(db, ct),
                phone,
                thread,
                (introduce, titles) =>
                    outcome?.Effect switch
                    {
                        MessageEntry.Created => WordingRules.Added(
                            outcome.Item,
                            text.Zone,
                            titles,
                            introduce
                        ),
                        MessageEntry.Linked => WordingRules.Linked(
                            outcome.Item,
                            text.Zone,
                            titles,
                            introduce
                        ),
                        MessageEntry.Suggested => WordingRules.Suggested(
                            outcome.Item,
                            text.Zone,
                            titles,
                            introduce
                        ),
                        _ => WordingRules.Nothing(introduce),
                    },
                ct
            );
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // A conversation that has all the links it can have goes on without this one. Its message still names the item.
    private async Task Link(Guid thread, SmsItem item, CancellationToken ct)
    {
        try
        {
            await sender.Send(new LinkSmsThreadCommand(thread, item.Kind, item.Id, true), ct);
        }
        catch (ApiErrorException error)
        {
            logger.LogWarning("A text conversation was not linked ({Reason}).", error.Message);
        }
    }
}
