using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Commands.AnswerBySms;
using DayByDay.Sms.Business.Message.Commands.CompleteBySms;
using DayByDay.Sms.Business.Message.Commands.ControlSms;
using DayByDay.Sms.Business.Message.Commands.NoteBySms;
using DayByDay.Sms.Business.Message.Commands.SnoozeBySms;
using DayByDay.Sms.Business.Message.Commands.SortSms;
using DayByDay.Sms.Business.Message.Commands.WriteBySms;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Sms.Business.Message.Commands.ApplySmsReceipt;

// Finds out what one text message means and hands it to the handler of that action, in this order:
// 1. An opt-out comes before everything and is never read by anybody else.
// 2. The few words with one meaning need nothing more when it is certain what they answer.
// 3. OpenAI reads the person's own words, when the user turned that on. It only points to one of the things that the text
//    can be about, and this code and the handler of the action check that.
// 4. When it is still not certain, nothing is done with a text of the user. A text of another person stays in the
//    conversation in which the user wrote to them last, or in a free one, where it can reach nobody but the user.
// 5. When the user turned that on, OpenAI then looks for a task or an event in the text. A text of the user that answers
//    nothing is a note for that.
internal sealed class ApplySmsReceiptCommandHandler(
    SmsStore store,
    SmsReceipts receipts,
    SmsMatters matters,
    SmsLedger ledger,
    SmsPolicy policy,
    IOpenAiService openai,
    ISender sender,
    ILogger<ApplySmsReceiptCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<ApplySmsReceiptCommand, bool>
{
    // OpenAI reads at most this many texts of one user in a day, so nobody can run up its cost by writing.
    private const int ReadingsPerDay = 200;

    // What to do with a text, or the reason why nothing is done. Sort says that it can belong in the planner.
    private sealed record Decision(IRequest<bool>? Next, string Problem = "unclear", bool Sort = false);

    public async Task<bool> Handle(ApplySmsReceiptCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        if (
            !await receipts.Claim(db, command.ReceiptId, ct)
            || await receipts.Open(db, command.ReceiptId, ct) is not { } letter
        )
        {
            return false;
        }
        if (letter.Receipt.Control != null)
        {
            return await sender.Send(new ControlSmsCommand(command.ReceiptId), ct);
        }
        var found = await matters.Find(db, letter, ct);
        var decision = found.User ? await User(letter, found, ct) : await Person(letter, found, ct);
        if (
            decision is { Next: null, Problem: "unclear" or "nothing_waits" or "closed" }
            && found.Sorting
            && policy.ActionsOn
            && ReplyRules.Read(letter.Payload.Text) == null
        )
        {
            decision = new(new NoteBySmsCommand(command.ReceiptId), Sort: true);
        }
        var handled =
            decision.Next == null
                ? await SetAside(db, command.ReceiptId, decision.Problem, ct)
                : await sender.Send(decision.Next, ct);
        if (handled && decision.Sort && found.Sorting)
        {
            await sender.Send(new SortSmsCommand(command.ReceiptId), ct);
        }
        return handled;
    }

    private async Task<Decision> User(SmsReceipts.Letter letter, SmsMatters.Found found, CancellationToken ct)
    {
        var id = letter.Receipt.Id;
        var text = letter.Payload.Text;
        if (letter.Payload.Files > 0)
        {
            return new(null, "file");
        }
        if (!found.Commands)
        {
            return new(null, "commands_off");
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
                : done ? new(new CompleteBySmsCommand(id, new(reminder.ThreadId)))
                : new(new SnoozeBySmsCommand(id, new(reminder.ThreadId), command.Minutes));
        }
        // Nothing is left to do about a reminder of something that is over.
        var open = found.Matters.Where(matter => !matter.Reminder || matter.Open).ToArray();
        if (open.All(matter => matter.Closed))
        {
            return new(null, open.Length == 0 ? "nothing_waits" : "closed");
        }
        if (!found.Reading)
        {
            return new(
                command == null && MatterRules.OnlyQuestion(found.Matters) is { } question
                    ? new AnswerBySmsCommand(id, new(question.ThreadId), text)
                    : null
            );
        }
        // Someone who counts on OpenAI also writes to DayByDay itself. Without it such a text must not reach a person.
        var (reading, problem) = await Read(letter, found, open, ct);
        if (reading == null)
        {
            return new(null, problem!);
        }
        if (ReadingRules.Find(reading, open) is not { } matter)
        {
            return new(null);
        }
        var target = new SmsTarget(matter.ThreadId, Read: true, Chosen: open.Length > 1);
        return new(
            (reading.Action, matter.Reminder) switch
            {
                (ReadingRules.Done, true) => new CompleteBySmsCommand(id, target),
                (ReadingRules.Snooze, true) when ReplyRules.IsSnooze(reading.Minutes) =>
                    new SnoozeBySmsCommand(id, target, reading.Minutes!.Value),
                (ReadingRules.Answer, false) when ReadingRules.Quote(text, reading.Words) is { } words =>
                    new AnswerBySmsCommand(id, target, words),
                _ => null,
            }
        );
    }

    private async Task<Decision> Person(
        SmsReceipts.Letter letter,
        SmsMatters.Found found,
        CancellationToken ct
    )
    {
        var id = letter.Receipt.Id;
        var text = letter.Payload.Text;
        if (found.Matters.FirstOrDefault(matter => !matter.Closed) is not { } last)
        {
            return new(new WriteBySmsCommand(id, null, false), Sort: true);
        }
        if (ReplyRules.Read(text) is { Word: ReplyRules.Confirm } && MatterRules.Confirms(found.Matters))
        {
            return new(new WriteBySmsCommand(id, new(last.ThreadId), true));
        }
        // Reading adds something when the text can belong to several conversations or can confirm an appointment.
        if (
            found.Reading
            && text.Length > 0
            && !CodeRules.Has(text)
            && (found.Matters.Count > 1 || last is { Open: true, Timed: true })
            && (await Read(letter, found, found.Matters, ct)).Reading is { } reading
            && ReadingRules.Find(reading, found.Matters) is { Closed: false } matter
        )
        {
            var confirms = reading.Action == ReadingRules.Confirm && matter is { Open: true, Timed: true };
            return new(
                new WriteBySmsCommand(id, new(matter.ThreadId, Read: confirms || matter != last), confirms),
                Sort: !confirms
            );
        }
        return new(new WriteBySmsCommand(id, new(last.ThreadId), false), Sort: true);
    }

    // What OpenAI understood, or the reason why it did not read the text. A request that failed is not made again, because it
    // may have cost something. The log names the reason and no text.
    private async Task<(ReadingRules.Reading? Reading, string? Problem)> Read(
        SmsReceipts.Letter letter,
        SmsMatters.Found found,
        IReadOnlyList<MatterRules.Matter> entries,
        CancellationToken ct
    )
    {
        if ((await openai.Status(ct)).Sms.Problem is { } missing)
        {
            return (null, missing);
        }
        if (
            !await ledger.Take("reading", store.Subject, SmsLedger.Day, ReadingsPerDay, clock.GetUtcNow(), ct)
        )
        {
            return (null, "reading_limit");
        }
        try
        {
            var answer = await openai.Respond(
                ReadingRules.Prompt(
                    letter.Payload.Text,
                    found.User,
                    entries,
                    letter.Receipt.CreatedUtc,
                    found.Zone
                ),
                ct
            );
            return (ReadingRules.Parse(answer), null);
        }
        catch (ApiErrorException error)
        {
            logger.LogWarning("OpenAI did not read a text message ({Reason}).", error.Message);
            return (null, error.Message);
        }
    }

    private async Task<bool> SetAside(SmsDbContext db, Guid id, string problem, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await receipts.Open(db, id, ct) is not { } letter)
        {
            return false;
        }
        await receipts.Review(db, letter, problem, null, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
