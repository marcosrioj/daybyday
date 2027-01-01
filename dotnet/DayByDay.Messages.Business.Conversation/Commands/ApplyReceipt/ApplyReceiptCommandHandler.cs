using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Commands.CompleteByReply;
using DayByDay.Messages.Business.Conversation.Commands.FileReply;
using DayByDay.Messages.Business.Conversation.Commands.KeepNote;
using DayByDay.Messages.Business.Conversation.Commands.RelayReply;
using DayByDay.Messages.Business.Conversation.Commands.SnoozeByReply;
using DayByDay.Messages.Business.Conversation.Commands.SortMessage;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Commands.ControlSms;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Commands.ApplyReceipt;

// Finds out what one message means, whatever its channel, and hands it to the handler of that action, in this order:
// 1. The message is saved, so that it is there whatever comes next.
// 2. An opt-out comes before everything and is never read by anybody else.
// 3. The few words with one meaning need nothing more when it is certain what they answer.
// 4. OpenAI reads the person's own words, when the user turned that on. It only points to one of the things that the message
//    can be about, and this code and the handler of the action check that.
// 5. When it is still not certain, nothing is done with a message of the user. A message of another person stays in the
//    conversation in which the user wrote to them last, or in a free one, where it can reach nobody but the user.
// 6. When the user turned that on, OpenAI then looks for a task or an event in the message. A message of the user that
//    answers nothing is a note for that.
internal sealed class ApplyReceiptCommandHandler(
    MessageStore store,
    Letters letters,
    MessageChannelSet channels,
    Outcomes outcomes,
    DailyLimits limits,
    IOpenAiService openai,
    ISender sender,
    ILogger<ApplyReceiptCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<ApplyReceiptCommand, bool>
{
    // What to do with a message, or the reason why nothing is done. Sort says that it can belong in the planner, and Asked that
    // OpenAI read it and found nothing to do.
    private sealed record Decision(
        IRequest<bool>? Next,
        string Problem = "unclear",
        bool Sort = false,
        bool Asked = false
    );

    public async Task<bool> Handle(ApplyReceiptCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        if (
            (command.Replay == null && !await letters.Claim(db, command.ReceiptId, ct))
            || await letters.Take(db, command.ReceiptId, ct, command.Replay) is not { } letter
        )
        {
            return false;
        }
        if (letter.Receipt.Control != null)
        {
            return await sender.Send(new ControlSmsCommand(command.ReceiptId), ct);
        }
        command.Replay?.Reply.Start();
        var channel = channels.Of(letter);
        var found = await channel.Find(db, letter, ct);
        command.Replay?.Configure(found.Allows);
        var decision = found.User ? await User(db, letter, found, ct) : await Person(db, letter, found, ct);
        if (
            decision is { Next: null, Problem: "unclear" or "nothing_waits" or "closed" }
            && found.Allows.Is(MessageOperations.Sorting)
            && channel.ActionsOn
            && ReplyRules.Read(letter.Text) == null
        )
        {
            decision = new(new KeepNoteCommand(letter.Arrival, decision.Asked), Sort: true);
        }
        if (command.Replay is { } run)
        {
            (string proposal, Guid? thread) = decision.Next switch
            {
                CompleteByReplyCommand complete => ("done", (Guid?)complete.Target.ThreadId),
                SnoozeByReplyCommand snooze => ("snooze", snooze.Target.ThreadId),
                RelayReplyCommand relay => ("relay", relay.Target.ThreadId),
                FileReplyCommand file => (file.Confirms ? "confirm" : "file", file.Target?.ThreadId),
                KeepNoteCommand => ("note", null),
                _ => ("review", null),
            };
            run.Reply.Proposal ??= proposal;
            run.Reply.ThreadId = thread;
        }
        var handled =
            decision.Next == null
                ? await SetAside(db, letter.Arrival, decision, ct)
                : await sender.Send(decision.Next, ct);
        if (handled && decision.Sort)
        {
            await sender.Send(
                new SortMessageCommand(command.ReceiptId, command.Replay, letter.ReplyModel),
                ct
            );
        }
        return handled;
    }

    private async Task<Decision> User(MessagesDbContext db, Letter letter, Found found, CancellationToken ct)
    {
        var id = letter.Arrival;
        var text = letter.Text;
        if (letter.Files > 0)
        {
            return new(null, "file");
        }
        if (!found.Commands)
        {
            return new(null, "commands_off");
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            return new(null, "no_words");
        }
        var command = ReplyRules.Read(text);
        if (
            command is { Word: ReplyRules.Done } or { Word: ReplyRules.Snooze, Minutes: > 0 }
            && found.Matters.Any(matter => matter.Reminder)
        )
        {
            // The word alone does not say which one of several reminders it answers, and nobody else can know.
            var done = command.Word == ReplyRules.Done;
            return MatterRules.LastReminder(found.Matters, done) is not { } reminder ? new(null, "several")
                : done ? new(new CompleteByReplyCommand(id, new(reminder.ThreadId)))
                : new(new SnoozeByReplyCommand(id, new(reminder.ThreadId), command.Minutes));
        }
        // Nothing is left to do about a reminder of something that is over.
        var open = found.Matters.Where(matter => !matter.Reminder || matter.Open).ToArray();
        if (open.All(matter => matter.Closed))
        {
            return new(null, open.Length == 0 ? "nothing_waits" : "closed");
        }
        if (found.Allows.Problem(MessageOperations.Replies) is { } missing)
        {
            // Someone who counts on OpenAI also writes to DayByDay itself. Without it such a text must not reach a person.
            return new(null, missing);
        }
        if (!found.Allows.Is(MessageOperations.Replies))
        {
            return new(
                command == null && MatterRules.OnlyQuestion(found.Matters) is { } question
                    ? new RelayReplyCommand(id, new(question.ThreadId), text)
                    : null
            );
        }
        var asked = Asked(found, open);
        // A code stays here, and it is put back into the words that go to a person.
        var (reading, problem) = await Read(db, letter, CodeRules.Without(text).Text, found, asked, ct);
        if (reading == null)
        {
            return new(null, problem!);
        }
        if (ReadingRules.Find(reading, asked) is not { } matter)
        {
            return new(null, Asked: true);
        }
        var target = new ReplyTarget(matter.ThreadId, Read: true, Chosen: asked.Count > 1);
        var allows = found.Allows;
        return (reading.Action, matter.Reminder) switch
        {
            (ReadingRules.Done or ReadingRules.Snooze, true)
                when allows.Problem(MessageOperations.Actions) is { } blocked => new(null, blocked),
            (ReadingRules.Done or ReadingRules.Snooze, true) when !allows.Is(MessageOperations.Actions) =>
                new(null, "actions_not_chosen"),
            (ReadingRules.Done, true) => new(new CompleteByReplyCommand(id, target, letter.ReplyModel)),
            (ReadingRules.Snooze, true) when ReplyRules.IsSnooze(reading.Minutes) => new(
                new SnoozeByReplyCommand(id, target, reading.Minutes!.Value)
            ),
            (ReadingRules.Answer, false) when !allows.Is(MessageOperations.Relay) => new(
                null,
                allows.Problem(MessageOperations.Relay) ?? "relay_not_chosen"
            ),
            (ReadingRules.Answer, false) when ReadingRules.Quote(text, reading.Words) is { } words => new(
                new RelayReplyCommand(id, target, words)
            ),
            _ => new(null, Asked: true),
        };
    }

    private async Task<Decision> Person(
        MessagesDbContext db,
        Letter letter,
        Found found,
        CancellationToken ct
    )
    {
        var id = letter.Arrival;
        var text = letter.Text;
        if (found.Matters.FirstOrDefault(matter => !matter.Closed) is not { } last)
        {
            return new(new FileReplyCommand(id, null, false), Sort: true);
        }
        if (CodeRules.UnsafeRequest(text))
        {
            return new(new FileReplyCommand(id, new(last.ThreadId), false, "unsafe_request"), Sort: true);
        }
        if (!found.Verified)
        {
            return new(new FileReplyCommand(id, new(last.ThreadId), false, "unverified"), Sort: true);
        }
        if (
            ReplyRules.Read(text) is { Word: ReplyRules.Confirm }
            && ReplyRules.Unconditional(text)
            && MatterRules.Confirms(found.Matters)
        )
        {
            return new(new FileReplyCommand(id, new(last.ThreadId), true));
        }
        // Reading adds something when the text can belong to several conversations or can confirm an appointment.
        var asked = Asked(found, found.Matters);
        var words = CodeRules.Safe(letter.Message.Channel, text);
        string? missed = null;
        ReadingRules.Reading? reading = null;
        if (
            found.Allows.Is(MessageOperations.Replies)
            && words is not ("" or CodeRules.Hidden)
            && (
                asked.Count > 1
                || (last is { Open: true, Timed: true } && found.Allows.Is(MessageOperations.Confirmations))
            )
        )
        {
            (reading, missed) = await Read(db, letter, words, found, asked, ct);
        }
        if (reading != null && ReadingRules.Find(reading, asked) is { Closed: false } matter)
        {
            var confirms =
                reading.Action == ReadingRules.Confirm
                && matter is { Open: true, Timed: true }
                && found.Allows.Is(MessageOperations.Confirmations)
                && ReplyRules.Unconditional(text);
            var other = matter != last;
            var target = new ReplyTarget(matter.ThreadId, confirms || other, other, last.ThreadId);
            var rejected = !confirms && reading.Action == ReadingRules.Confirm;
            return new(
                new FileReplyCommand(id, target, confirms, rejected ? "unclear" : null, Asked: true),
                Sort: !confirms
            );
        }
        return new(
            new FileReplyCommand(id, new(last.ThreadId), false, missed, Asked: reading != null),
            Sort: true
        );
    }

    // Without the choice to look for the conversation, only the one that answers for itself is read about.
    private static IReadOnlyList<MatterRules.Matter> Asked(
        Found found,
        IReadOnlyList<MatterRules.Matter> matters
    ) => found.Allows.Is(MessageOperations.Matching) ? matters : [.. matters.Take(1)];

    // What OpenAI understood, or the reason why it did not read the message. A request that failed or whose answer was lost is
    // not made again, because it may have cost something. The log names the reason and no text.
    private async Task<(ReadingRules.Reading? Reading, string? Problem)> Read(
        MessagesDbContext db,
        Letter letter,
        string words,
        Found found,
        IReadOnlyList<MatterRules.Matter> entries,
        CancellationToken ct
    )
    {
        var use = letter.Message.Channel == MessageChannels.Sms ? OpenAiUse.Sms : OpenAiUse.Email;
        var status = await openai.Status(ct);
        if ((use == OpenAiUse.Sms ? status.Sms : status.Email).Problem is { } missing)
        {
            return (null, missing);
        }
        var prompt = ReadingRules.Prompt(
            words,
            found.User,
            entries,
            letter.Receipt.CreatedUtc,
            found.Zone,
            use
        );
        if (!await limits.TakeReading(store, clock.GetUtcNow(), ct))
        {
            return (null, "reading_limit");
        }
        if (
            letter.Replay?.Existing != true
            && !await outcomes.Begin(db, letter.Message, MessageStages.Reply, prompt.SchemaName, ct)
        )
        {
            return (null, "interrupted");
        }
        try
        {
            letter.ReplyModel = use == OpenAiUse.Sms ? status.Sms : status.Email;
            letter.Replay?.Reply.Ask(letter.ReplyModel, prompt.SchemaName);
            var answer = await openai.Respond(prompt, ct);
            var reading = ReadingRules.Parse(answer);
            if (letter.Replay is { } replay)
            {
                replay.Reply.Proposal = reading.Action;
            }
            return (reading, null);
        }
        catch (ApiErrorException error)
        {
            letter.Replay?.Reply.End(MessageResults.Failed, error.Message);
            logger.LogWarning("OpenAI did not read a message ({Reason}).", error.Message);
            return (null, error.Message);
        }
    }

    private async Task<bool> SetAside(
        MessagesDbContext db,
        Arrival id,
        Decision decision,
        CancellationToken ct
    )
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await letters.Open(db, id, ct) is not { } letter)
        {
            return false;
        }
        await letters.Review(db, letter, decision.Problem, null, ct, decision.Asked);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
