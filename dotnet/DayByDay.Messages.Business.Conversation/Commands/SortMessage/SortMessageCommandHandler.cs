using System.Text.Json;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Commands.LinkThread;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Commands.SortMessage;

// What OpenAI decides reaches the planner through the planner's own services, which record it and can undo it:
// 1. It adds a task or an event, unless the planner has it already, or offers it when the user wants to decide first. One
//    message adds one record at most.
// 2. It links the conversation to the task or event that the message is about.
// 3. A change of something that exists is only kept as a suggestion. The user applies it or not. An appointment that moved
//    is such a change, so it makes no second record.
// Nothing is deleted and nobody else is written to. Each of the three happens only when the user chose it, and the outcome
// says so when one did not. When OpenAI does not answer, the message stays as it is, and only the user's own waits for a
// review then.
internal sealed class SortMessageCommandHandler(
    MessageStore store,
    OperationContext operations,
    PlannerItems items,
    MessageChannelSet channels,
    Outcomes outcomes,
    DailyLimits limits,
    IOpenAiService openai,
    ISender sender,
    ILogger<SortMessageCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<SortMessageCommand, bool>
{
    private const int Before = 4;

    private sealed record Text(
        MessageEntry Message,
        ConversationEntry Thread,
        UserKey Key,
        IMessageChannel Channel,
        SortJob Job,
        ReplayRun? Replay,
        OpenAiModelDto? ReplyModel
    );

    private sealed record Reading(
        string Answer,
        DateTimeOffset Now,
        List<PlannerItem> Own,
        List<PlannerItem> Near,
        IReadOnlyList<PlannerItem> Entries,
        OpenAiModelDto Model,
        string Prompt
    );

    // Each message is sorted once.
    private sealed record Wait(MessageEntry Message, ConversationEntry Thread, bool Lost);

    // Effect is null when nothing about the message is worth a word in the conversation. Link says that the conversation
    // gets the item.
    private sealed record Outcome(
        string Status,
        string? Reason = null,
        string? Effect = null,
        PlannerItem? Item = null,
        SortingRules.Proposal? Change = null,
        SortingRules.Offer? Offer = null,
        bool Link = false
    );

    public async Task<bool> Handle(SortMessageCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var replay = command.Replay;
        replay?.Sorting.Start();
        if (await Find(db, command.ReceiptId, replay?.Existing == true, ct) is not { } wait)
        {
            replay?.Sorting.End(MessageResults.Skipped, "nothing_waits");
            return false;
        }
        var key = await store.Key(ct);
        var channel = channels.Of(wait.Message);
        if (
            replay != null
            && (
                await channel.ReplayProblem(db, replay, ct) != null
                || await db.Installations.AnyAsync(row => row.HeldUtc != null, ct)
            )
        )
        {
            replay.Sorting.End(MessageResults.Skipped, "changed");
            if (!replay.Existing)
            {
                await Leave(db, wait, key, "changed", ct);
            }
            return false;
        }
        var (job, problem) = await channel.Sort(db, wait.Message, key, ct);
        if (
            job != null
            && wait.Message.Leg == MessageEntry.Participant
            && (
                CodeRules.UnsafeRequest(job.Words)
                || CodeRules.UnsafeRequest(job.Mail?.Subject)
                || (job.Words.Length == 0 && CodeRules.UnsafeRequest(job.Mail?.Quoted))
            )
        )
        {
            (job, problem) = (null, "unsafe_request");
        }
        if (job == null)
        {
            replay?.Sorting.End(MessageResults.Skipped, problem);
            if (replay?.Existing != true)
            {
                await Leave(db, wait, key, problem!, ct);
            }
            return false;
        }
        var text = new Text(wait.Message, wait.Thread, key, channel, job, replay, command.ReplyModel);
        replay?.Configure(job.Allows);
        if (wait.Lost)
        {
            await Finish(db, text, await Lost(job, ct), null, ct);
            return false;
        }
        var allows = job.Allows;
        if (!allows.Is(MessageOperations.Sorting) || !Useful(allows))
        {
            var reason = allows.Problem(MessageOperations.Sorting)
                ?? (allows.Is(MessageOperations.Sorting) ? "nothing_chosen" : "sorting_off");
            await Finish(db, text, new(MessageResults.Skipped, reason), null, ct);
            return false;
        }
        try
        {
            var (stopped, reading) = await Read(db, text, ct);
            return await Finish(db, text, stopped, reading, ct);
        }
        catch (ApiErrorException error)
        {
            // A request that failed is not made again, because it may have cost something. The log names no text.
            logger.LogWarning("A message was not sorted ({Reason}).", error.Message);
            return await Finish(db, text, new(MessageResults.Failed, error.Message), null, ct);
        }
    }

    private async Task<bool> Finish(
        MessagesDbContext db,
        Text text,
        Outcome? stopped,
        Reading? reading,
        CancellationToken ct
    )
    {
        var outcome = await Record(db, text, stopped, reading, ct);
        if (outcome is { Link: true, Item: { } item })
        {
            await Link(text.Thread.Id, item, ct);
        }
        return outcome.Effect != null;
    }

    // Nobody knows what OpenAI said, and it is not asked again. What came of it before the process stopped is in the planner
    // under the name of this message.
    private async Task<Outcome> Lost(SortJob job, CancellationToken ct) =>
        await items.Made(job.Provider, [job.ExternalId], ct) is [var (_, item), ..]
            ? new(MessageResults.Created, null, MessageEntry.Created, item, Link: true)
            : new(MessageResults.Failed, "interrupted");

    private static bool Useful(PreferenceRules.Effective allows) =>
        allows.Creation != PreferenceEntry.Off
        || allows.Is(MessageOperations.Linking)
        || allows.Is(MessageOperations.Suggestions);

    // Lost says that OpenAI was asked and the process stopped before its answer was saved. Null when nothing waits.
    private static async Task<Wait?> Find(
        MessagesDbContext db,
        Guid receipt,
        bool replay,
        CancellationToken ct
    )
    {
        var message = await db
            .Messages.AsNoTracking()
            .SingleOrDefaultAsync(row => row.ReceiptId == receipt && row.ConversationId != null, ct);
        if (message == null)
        {
            return null;
        }
        var step = await db
            .Outcomes.AsNoTracking()
            .SingleOrDefaultAsync(
                row =>
                    row.MessageId == message.Id
                    && row.Stage == MessageStages.Sorting
                    && row.FinishedUtc == null,
                ct
            );
        return !replay && step == null
            ? null
            : new(
                message,
                await db
                    .Conversations.AsNoTracking()
                    .SingleAsync(row => row.Id == message.ConversationId, ct),
                !replay && step!.Status != MessageResults.Waiting
            );
    }

    // A rule keeps it from OpenAI. The message stays where it is.
    private async Task Leave(
        MessagesDbContext db,
        Wait wait,
        UserKey key,
        string reason,
        CancellationToken ct
    )
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await db.Messages.SingleOrDefaultAsync(row => row.Id == wait.Message.Id, ct) is { } message)
        {
            var announce = await outcomes.Set(
                db,
                message,
                MessageStages.Sorting,
                MessageResults.Skipped,
                OutcomeEntry.Rule,
                reason,
                null,
                ct
            );
            if (
                announce
                && reason is not ("blocked" or "changed")
                && await db.Conversations.SingleOrDefaultAsync(row => row.Id == message.ConversationId, ct)
                    is { } thread
            )
            {
                await channels.Of(message).Announce(db, key, message, thread, ct);
            }
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    // Reserve the actual quota before calling the model, outside the transaction that applies its answer.
    private async Task<(Outcome? Stopped, Reading? Reading)> Read(
        MessagesDbContext db,
        Text text,
        CancellationToken ct
    )
    {
        var (message, job) = (text.Message, text.Job);
        var allows = job.Allows;
        var status = await openai.Status(ct);
        if ((message.Channel == MessageChannels.Sms ? status.Sms : status.Email).Problem is { } missing)
        {
            return (new(MessageResults.Failed, missing), null);
        }
        var now = clock.GetUtcNow();
        var own = await Own(db, text.Thread, ct);
        var near =
            allows.Is(MessageOperations.Linking) || allows.Is(MessageOperations.Suggestions)
                ? await items.Near(now, job.Zone, ct)
                : [];
        var said = await Said(db, text, ct);
        var entries = SortingRules.Choose(own, near, said.Select(line => line.Text).Append(job.Words));
        var prompt = text.Channel.SortPrompt(
            job,
            entries,
            own.Select(item => (item.Kind, item.Id)).ToHashSet(),
            said,
            message.CreatedUtc
        );
        if (!await limits.TakeSorting(store, message.Channel, job.Sender, now, ct))
        {
            return (new(MessageResults.Failed, "reading_limit"), null);
        }
        if (
            text.Replay?.Existing != true
            && !await outcomes.Begin(db, message, MessageStages.Sorting, prompt.SchemaName, ct)
        )
        {
            return (new(MessageResults.Failed, "interrupted"), null);
        }
        var model = message.Channel == MessageChannels.Sms ? status.Sms : status.Email;
        text.Replay?.Sorting.Ask(model, prompt.SchemaName);
        var answer = await openai.Respond(prompt, ct);
        return (null, new(answer, now, own, near, entries, model, prompt.SchemaName));
    }

    private async Task<Outcome> Decide(
        MessagesDbContext db,
        Text text,
        MessageEntry message,
        Reading reading,
        CancellationToken ct
    )
    {
        var (answer, now, own, near, entries, _, _) = reading;
        var job = text.Job;
        // The choices can change while OpenAI thinks. What it says counts for what the user wants now.
        var (present, _) = await text.Channel.Sort(db, message, text.Key, ct);
        if (present == null || !present.Allows.Is(MessageOperations.Sorting))
        {
            return new(MessageResults.Skipped, "changed");
        }
        var allows = present.Allows;
        if (
            message.Version != text.Message.Version
            || present.Zone.Id != job.Zone.Id
            || await db.Installations.AnyAsync(row => row.HeldUtc != null, ct)
        )
        {
            return new(MessageResults.Skipped, "changed");
        }
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, job.Zone).DateTime);
        var decision = text.Channel.ParseSort(answer, entries.Count, today);
        if (text.Replay is { } run)
        {
            run.Configure(allows);
            run.Sorting.Proposal = decision.Kind;
            if (ReplayRules.Protected(message) is { } reason)
            {
                var prior =
                    message.ItemId == null ? null : await items.Find(message.ItemKind!, message.ItemId, ct);
                run.Sorting.Duplicate = reason;
                return new(MessageResults.Skipped, reason, Item: prior);
            }
        }
        if (decision.Kind is SortingRules.Link or SortingRules.Change)
        {
            var target = entries[decision.Entry!.Value - 1];
            var current = await items.Find(target.Kind, target.Id, ct);
            if (current == null || current.Version != target.Version || current.ReadOnly != target.ReadOnly)
            {
                return new(
                    MessageResults.Skipped,
                    current == null ? "item_removed" : "item_changed",
                    Item: current
                );
            }
        }
        async Task<MessageProcessing> Processing(string status)
        {
            var operation =
                decision.Kind == SortingRules.Change
                    ? MessageOperations.Suggestions
                    : MessageOperations.Creation;
            var choice = allows.Choices[operation];
            var sort = new MessageProcessing.Sort(
                status,
                decision.Kind,
                $"{operation} {choice.Value} ({choice.Origin})",
                reading.Model,
                reading.Prompt,
                reading.Now
            );
            return await MessageProcessing.Capture(
                db,
                message,
                text.Replay,
                text.ReplyModel,
                clock.GetUtcNow(),
                ct,
                sort
            );
        }
        var outcome = decision.Kind switch
        {
            SortingRules.Task or SortingRules.Event => await Create(
                text,
                allows,
                decision,
                own,
                near,
                Processing,
                ct
            ),
            SortingRules.Link or SortingRules.Change => Match(
                text,
                allows,
                decision,
                entries[decision.Entry!.Value - 1],
                own,
                job.Zone
            ),
            _ => new Outcome(MessageResults.Ignored),
        };
        if (outcome.Change != null)
        {
            return outcome with
            {
                Change = outcome.Change with { Processing = await Processing(outcome.Status) },
            };
        }
        return outcome;
    }

    private async Task<Outcome> Create(
        Text text,
        PreferenceRules.Effective allows,
        SortingRules.Decision decision,
        List<PlannerItem> own,
        List<PlannerItem> near,
        Func<string, Task<MessageProcessing>> processing,
        CancellationToken ct
    )
    {
        var job = text.Job;
        if (
            text.Replay != null
            && await items.Made(job.Provider, [job.ExternalId], ct) is [var (_, made), ..]
        )
        {
            text.Replay.Sorting.Duplicate = "source";
            return Found(text, allows, made, own, "repeated");
        }
        if (SortingRules.Repeated(decision, [.. own, .. near], job.Zone) is { } same)
        {
            return Found(text, allows, same, own, "repeated");
        }
        if (await text.Channel.Repeated(job, decision, ct) is { } known)
        {
            return Found(text, allows, known, own, "repeated");
        }
        if (allows.Creation == PreferenceEntry.Off)
        {
            return new(MessageResults.Ignored, "creation_off");
        }
        var offer = SortingRules.Add(
            decision,
            text.Channel.Describe(job, decision),
            job.Zone,
            allows.TaskListId ?? job.TaskListId,
            job.MeetingLink,
            job.Provider,
            job.ExternalId
        );
        if (allows.Creation == PreferenceEntry.Review)
        {
            return new(
                MessageResults.Offered,
                null,
                MessageEntry.Offered,
                Offer: offer with
                {
                    Processing = await processing(MessageResults.Offered),
                }
            );
        }
        var trail = await processing(MessageResults.Created);
        using var details = operations.Describe(trail.Fields(clock.GetUtcNow()));
        var (item, existing) = await items.Add(offer, ct);
        return existing
            ? Found(text, allows, item, own, "repeated")
            : new(MessageResults.Created, null, MessageEntry.Created, item, Link: true);
    }

    // The message is about an entry, or changes something in it.
    private static Outcome Match(
        Text text,
        PreferenceRules.Effective allows,
        SortingRules.Decision decision,
        PlannerItem item,
        List<PlannerItem> own,
        TimeZoneInfo zone
    )
    {
        if (
            decision.Kind != SortingRules.Change
            || SortingRules.Compare(decision, item, zone) is not { } change
        )
        {
            return Found(text, allows, item, own, null);
        }
        if (item.ReadOnly)
        {
            return Found(text, allows, item, own, "read_only");
        }
        return allows.Is(MessageOperations.Suggestions)
            ? new(
                MessageResults.Suggested,
                null,
                MessageEntry.Suggested,
                item,
                change,
                Link: allows.Is(MessageOperations.Linking)
            )
            : Found(
                text,
                allows,
                item,
                own,
                allows.Problem(MessageOperations.Suggestions) ?? "suggestions_off"
            );
    }

    // Every message of a conversation with a person is about its items, so only another one is worth a word. The user's own
    // notes are about different things.
    private static Outcome Found(
        Text text,
        PreferenceRules.Effective allows,
        PlannerItem item,
        List<PlannerItem> own,
        string? reason
    ) =>
        text.Message.Leg != MessageEntry.Owner
        && own.Any(other => other.Kind == item.Kind && other.Id == item.Id)
            ? new(MessageResults.Linked, reason ?? "already_linked", Item: item)
        : !allows.Is(MessageOperations.Linking)
            ? new(
                MessageResults.Ignored,
                reason ?? allows.Problem(MessageOperations.Linking) ?? "linking_off",
                Item: item
            )
        : new(MessageResults.Linked, reason, MessageEntry.Linked, item, Link: true);

    // The items of the conversation: the one with which it began and those linked to it.
    private async Task<List<PlannerItem>> Own(
        MessagesDbContext db,
        ConversationEntry thread,
        CancellationToken ct
    )
    {
        var names = (await items.Linked(db, [thread.Id], ct))[thread.Id].Select(row => (row.Kind, row.Id));
        var found = new List<PlannerItem>();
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
    private static async Task<MatterRules.Line[]> Said(MessagesDbContext db, Text text, CancellationToken ct)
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
                && row.State != MessageStates.Draft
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
                    CodeRules.Safe(
                        row.Channel,
                        WrittenRules.Words(row.Channel, text.Key.OpenBody(row.Id, row.Body))
                    )
                )),
        ];
    }

    // The message says what it did, or for the user's own message why it did nothing. The outcome says it for every message.
    private async Task<Outcome> Record(
        MessagesDbContext db,
        Text text,
        Outcome? stopped,
        Reading? reading,
        CancellationToken ct
    )
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var message = await db.Messages.SingleOrDefaultAsync(row => row.Id == text.Message.Id, ct);
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == text.Thread.Id, ct);
        if (message == null || thread == null)
        {
            text.Replay?.Sorting.End(MessageResults.Skipped, "changed");
            return new(MessageResults.Skipped, "changed");
        }
        if (
            stopped == null
            && text.Replay != null
            && (
                thread.State != ConversationEntry.Open
                || thread.ExpiresUtc <= clock.GetUtcNow()
                || thread.Version != text.Thread.Version
                || await text.Channel.ReplayProblem(db, text.Replay, ct) != null
            )
        )
        {
            stopped = new(MessageResults.Skipped, "changed");
        }
        var outcome = stopped ?? await Decide(db, text, message, reading!, ct);
        var existing = text.Replay?.Existing == true;
        var announce = false;
        if (!existing)
        {
            announce = await outcomes.Set(
                db,
                message,
                MessageStages.Sorting,
                outcome.Status,
                outcome.Status == MessageResults.Skipped ? OutcomeEntry.Rule : OutcomeEntry.Ai,
                outcome.Reason,
                outcome.Item,
                ct
            );
        }
        else if (
            outcome.Status is MessageResults.Ignored or MessageResults.Offered or MessageResults.Suggested
        )
        {
            message.ReprocessedSortUtc = clock.GetUtcNow();
        }
        var own = !existing && message.Leg == MessageEntry.Owner;
        // A failed or skipped sort leaves explicit forwarding and replies as they were.
        var notify =
            outcome.Link
            || outcome.Status is MessageResults.Failed or MessageResults.Skipped
            || await ConversationLinks.HasLink(db, thread, ct);
        if (announce && notify)
        {
            await text.Channel.Announce(db, text.Key, message, thread, ct);
        }
        if (outcome.Effect != null || own)
        {
            Mark(message, thread, text.Key, outcome, clock.GetUtcNow());
            if (own && notify)
            {
                await Tell(db, text, message, thread, outcome, ct);
            }
        }
        if (notify && text.Job.Allows.Notices && outcome.Effect is not (null or MessageEntry.Linked))
        {
            Ring(db, message, outcome, clock.GetUtcNow());
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (text.Replay is { } run)
        {
            var step = run.Sorting;
            step.ThreadId = thread.Id;
            if (outcome.Reason is "repeated" or "already_linked")
            {
                step.Duplicate ??= outcome.Reason;
            }
            step.End(
                outcome.Status,
                outcome.Reason ?? (outcome.Status == MessageResults.Ignored ? "nothing_to_add" : null),
                outcome.Item,
                outcome.Effect != null,
                outcome.Offer?.Kind,
                outcome.Effect
            );
        }
        return outcome;
    }

    private static void Mark(
        MessageEntry message,
        ConversationEntry thread,
        UserKey key,
        Outcome outcome,
        DateTimeOffset now
    )
    {
        if (outcome.Effect == null)
        {
            message.Reason = outcome.Reason ?? "nothing_to_add";
        }
        else
        {
            message.Effect = outcome.Effect;
            message.ItemKind = outcome.Offer == null ? outcome.Item!.Kind : null;
            message.ItemId = outcome.Offer == null ? outcome.Item!.Id : null;
            message.Proposal =
                outcome.Offer != null ? key.SealProposal(message.Id, JsonSerializer.Serialize(outcome.Offer))
                : outcome.Change != null
                    ? key.SealProposal(message.Id, JsonSerializer.Serialize(outcome.Change))
                : null;
        }
        if (outcome.Effect is null or MessageEntry.Suggested or MessageEntry.Offered)
        {
            message.NeedsReview = true;
            thread.NeedsReview = true;
        }
        message.Version++;
        message.UpdatedUtc = now;
        thread.Version++;
    }

    // The bell says what came without the user, and what waits for them.
    private static void Ring(
        MessagesDbContext db,
        MessageEntry message,
        Outcome outcome,
        DateTimeOffset now
    ) =>
        db.Notifications.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                UserId = db.UserScope,
                Kind =
                    outcome.Effect == MessageEntry.Created
                        ? NotificationEntry.Record
                        : NotificationEntry.Decision,
                ItemKind = outcome.Item?.Kind,
                ItemId = outcome.Item?.Id,
                ListId = outcome.Item?.ListId,
                MessageId = message.Id,
                CreatedUtc = now,
            }
        );

    private static Task Tell(
        MessagesDbContext db,
        Text text,
        MessageEntry message,
        ConversationEntry thread,
        Outcome outcome,
        CancellationToken ct
    ) =>
        text.Channel.Answer(
            db,
            text.Key,
            message.ReceiptId!.Value,
            thread,
            (introduce, titles) =>
                (outcome.Effect, outcome.Item) switch
                {
                    (MessageEntry.Created, { } item) => WordingRules.Added(
                        item,
                        text.Job.Zone,
                        titles,
                        introduce
                    ),
                    (MessageEntry.Linked, { } item) => WordingRules.Linked(
                        item,
                        text.Job.Zone,
                        titles,
                        introduce
                    ),
                    (MessageEntry.Suggested, { } item) => WordingRules.Suggested(
                        item,
                        text.Job.Zone,
                        titles,
                        introduce
                    ),
                    _ => WordingRules.Nothing(introduce),
                },
            ct
        );

    // A conversation that has all the links it can have goes on without this one. Its message still names the item.
    private async Task Link(Guid thread, PlannerItem item, CancellationToken ct)
    {
        try
        {
            await sender.Send(new LinkThreadCommand(thread, item.Kind, item.Id, true), ct);
        }
        catch (ApiErrorException error)
        {
            logger.LogWarning("A conversation was not linked ({Reason}).", error.Message);
        }
    }
}
