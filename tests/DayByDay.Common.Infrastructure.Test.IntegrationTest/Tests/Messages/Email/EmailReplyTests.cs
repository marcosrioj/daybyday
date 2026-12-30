using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;

// Who can tell DayByDay something by email. An address, a thread and a word prove nothing, because anybody can write all of
// them. Only an answer that the mailbox itself sent, to nobody else and to a reminder that it holds, is the user speaking.
[Collection("planning")]
public sealed class EmailReplyTests(PlanningDatabase database)
{
    private const string Sam = "Sam Guest <sam@example.test>";
    private const string Lee = "Lee Example <lee@example.test>";
    private const string Event = ConversationEntry.Event;

    private static readonly DateTimeOffset Tomorrow = MessageHarness.Morning.AddHours(28);

    private static async Task<EmailRoute> Start(PlanningDatabase database)
    {
        var app = await MessageHarness.Start(database, SmsModes.Disabled, Postbox.Add);
        var ana = app.User();
        return new(app, ana, await ana.Mailbox());
    }

    // A task whose reminder is in the mailbox.
    private static async Task<(string Task, FakeMail Reminder)> Reminded(EmailRoute way, string title)
    {
        var task = await way.Chore(title);
        var reminder = way.Mailbox.Sent.Last(mail => mail.Subject == $"Reminder: {title}");
        return (task, reminder);
    }

    // The user answers a reminder with another program.
    private static async Task<MessageOutcomeDto> Says(EmailRoute way, FakeMail reminder, string text)
    {
        var mail = way.Mailbox.Writes(way.Mailbox.Address, $"Re: {reminder.Subject}", text, reminder);
        await way.App.Look();
        return (await way.Owner.Message(mail))!.Outcomes.Single(step => step.Stage == MessageStages.Reply);
    }

    // ---- which words are new ----

    // Every reminder says how to answer it, so the word DONE stands below almost every answer.
    [PlanningFact]
    public async Task OnlyTheWordsThatTheUserAddedAreACommand()
    {
        await using var way = await Start(database);
        const string attribution = "On Mon, Dec 28, 2026 at 10:02 AM Ana <ana@example.test> wrote:\n";
        (string Text, bool Done)[] rows =
        [
            (
                $"Thanks, I will look at it later.\n\n{attribution}> Reminder\n> Reply DONE when it is done.\n> DONE",
                false
            ),
            ($"\n\n{attribution}> DONE", false),
            (
                "Not yet\n\n-----Original Message-----\nFrom: Ana <ana@example.test>\nSent: Monday\nTo: Ana\n\nDONE",
                false
            ),
            ("Tomorrow\n--\nDONE Sample, Done Studio", false),
            ($"> Reply DONE when it is done.\nNot yet, it is a lot", false),
            ($"DONE\n\n{attribution}> Reminder\n> Reply SNOOZE for later.", true),
            ("done.\n\nSent from my iPhone", true),
            ("Done!\n--\nAna Sample\nSNOOZE Inc.", true),
        ];
        for (var index = 0; index < rows.Length; index++)
        {
            var (task, reminder) = await Reminded(way, $"Chore {index}");
            Assert.Contains("DONE", reminder.Text);
            var step = await Says(way, reminder, rows[index].Text);
            Assert.True(
                rows[index].Done == (await way.Owner.Todo(task)).Completed,
                $"{index}: {step.Status} {step.Reason}"
            );
            Assert.Equal(rows[index].Done ? MessageResults.Completed : MessageResults.Unclear, step.Status);
        }
        // What did nothing waits for the user, where they see their own words.
        Assert.Equal(5, (await way.Owner.Threads(new(NeedsReview: true))).Items.Length);
        Assert.Empty(way.App.OpenAi.Prompts);
        Assert.Equal(rows.Length, way.Mailbox.Sent.Count(mail => mail.Subject.StartsWith("Reminder: ")));
    }

    // Several reminders wait. Each answer is about the one below it, whichever came last.
    [PlanningFact]
    public async Task AnAnswerIsAboutTheReminderThatItAnswers()
    {
        await using var way = await Start(database);
        var (rent, first) = await Reminded(way, "Pay the rent");
        var (bill, second) = await Reminded(way, "Pay the Hydro bill");
        var step = await Says(way, first, "done");
        Assert.Equal((MessageResults.Completed, rent), (step.Status, step.ItemId));
        Assert.Equal((true, false), await Completed());
        // The same word once more finds it done and changes nothing.
        var before = (await way.Owner.Todo(rent)).Etag;
        step = await Says(way, first, "done");
        Assert.Equal((MessageResults.Completed, rent), (step.Status, step.ItemId));
        Assert.Equal(before, (await way.Owner.Todo(rent)).Etag);
        step = await Says(way, second, "snooze 60");
        Assert.Equal((MessageResults.Snoozed, bill), (step.Status, step.ItemId));
        Assert.Equal((true, false), await Completed());

        // The next one stands below the first in the mailbox, and either of them can be answered.
        await way.App.Pass(TimeSpan.FromMinutes(61));
        var last = way.Mailbox.Sent[^1];
        Assert.Equal((second.Subject, second.ThreadId), (last.Subject, last.ThreadId));
        step = await Says(way, second, "Done");
        Assert.Equal((MessageResults.Completed, bill), (step.Status, step.ItemId));

        async Task<(bool Rent, bool Bill)> Completed() =>
            ((await way.Owner.Todo(rent)).Completed, (await way.Owner.Todo(bill)).Completed);
    }

    // The task is not what the reminder said any more, so the word can mean something else.
    [PlanningFact]
    public async Task AnAnswerCountsOnlyForWhatTheReminderSaid()
    {
        await using var way = await Start(database);
        var (app, ana) = (way.App, way.Owner);
        var (rent, reminder) = await Reminded(way, "Pay the rent");
        await Update(rent, "Pay the rent and the deposit");
        Assert.Equal((MessageResults.Unclear, "item_changed"), await Said(reminder, "done"));
        Assert.False((await ana.Todo(rent)).Completed);

        // Somebody deleted it.
        (var bill, reminder) = await Reminded(way, "Pay the Hydro bill");
        var task = await ana.Todo(bill);
        await app.As<ITasksService, bool>(ana.Id, service =>
            service.Delete(bill, task.ListId, task.Etag, default)
        );
        Assert.Equal((MessageResults.Unclear, "item_removed"), await Said(reminder, "done"));

        // A task with an open step is not done with one word.
        (var plants, reminder) = await Reminded(way, "Water the plants");
        await app.As<ITaskChecklistService, string>(ana.Id, service =>
            service.Add(plants, null, new("Balcony"), default)
        );
        Assert.Equal(MessageResults.Unclear, (await Said(reminder, "done")).Status);
        Assert.False((await ana.Todo(plants)).Completed);

        async Task<(string Status, string? Reason)> Said(FakeMail mail, string text)
        {
            var step = await Says(way, mail, text);
            return (step.Status, step.Reason);
        }

        async Task Update(string id, string title)
        {
            var item = await ana.Todo(id);
            await app.As<ITasksService, string>(ana.Id, service =>
                service.Update(id, new(item.Etag, item.ListId, title, "", item.DueDate, false), default)
            );
        }
    }

    // ---- who is not the user ----

    [PlanningFact]
    public async Task NobodyElseSpeaksForTheUser()
    {
        await using var way = await Start(database);
        var (app, ana, mailbox) = (way.App, way.Owner, way.Mailbox);
        await ana.Sorts(MessageChannels.Email);
        var (rent, reminder) = await Reminded(way, "Pay the rent");
        Assert.Equal(1, await way.Reminders());

        // Somebody writes under the address of the user. The mailbox did not send it, whatever its headers prove.
        foreach (var verified in new[] { false, true })
        {
            var forged = mailbox.Receives(
                "Ana <ana@example.test>",
                "Re: Reminder: Pay the rent",
                "DONE",
                reminder,
                verified
            );
            await app.Look();
            Assert.Equal("own_address", await ana.Taken(forged));
            Assert.Null(await ana.Message(forged));
        }
        Assert.Empty(app.OpenAi.Prompts);

        // The same person at another mailbox of theirs is somebody who writes, and not the one who was reminded.
        var other = await ana.Mailbox("ana" + Postbox.Domain);
        var copy = other.Writes("ana@example.test", "Re: Reminder: Pay the rent", "DONE", reminder);
        way.Decides();
        var arrived = mailbox.Receives(
            "Ana <ana@postbox.example.test>",
            "Re: Reminder: Pay the rent",
            "DONE",
            reminder
        );
        await app.Look();
        Assert.Equal("written_elsewhere", await ana.Taken(copy, "ana" + Postbox.Domain));
        Assert.Equal(MessageEntry.Participant, (await ana.Message(arrived))!.Leg);

        // Sam got the reminder from Ana, with a question that is for Sam alone.
        var passed = mailbox.Writes("sam@example.test", "Fwd: Reminder: Pay the rent", "Done?", reminder);
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        way.Decides();
        var answer = mailbox.Receives(Sam, "Re: Fwd: Reminder: Pay the rent", "DONE", passed);
        await app.Look();
        Assert.False((await ana.Todo(rent)).Completed);
        var thread = await ana.Thread(answer);
        Assert.Equal(ConversationEntry.Guest, thread.Thread.Kind);
        Assert.Contains("Sam Guest", thread.Thread.People.Select(person => person.Name));
        Assert.Equal(
            [
                (MessageEntry.Out, MessageEntry.Owner, MessageEntry.Reminder),
                (MessageEntry.In, MessageEntry.Participant, MessageEntry.Answer),
                (MessageEntry.Out, MessageEntry.Participant, MessageEntry.Text),
                (MessageEntry.In, MessageEntry.Participant, MessageEntry.Answer),
            ],
            thread.Messages.Select(message => (message.Direction, message.Leg, message.Kind))
        );

        // Nor does a word to Sam and to herself at once count.
        var both = mailbox.Writes(
            "ana@example.test, sam@example.test",
            "Re: Reminder: Pay the rent",
            "Done",
            reminder
        );
        await app.Look();
        Assert.False((await ana.Todo(rent)).Completed);
        Assert.Equal((MessageEntry.Out, MessageEntry.Participant), (await Sides(both)));

        // Ana answers the reminder itself, and that still works in the same conversation.
        var step = await Says(way, reminder, "Done");
        Assert.Equal((MessageResults.Completed, rent), (step.Status, step.ItemId));
        Assert.Equal(1, await way.Reminders());

        async Task<(string, string)> Sides(FakeMail mail)
        {
            var message = (await ana.Message(mail))!;
            return (message.Direction, message.Leg);
        }
    }

    // A yes is about the appointment only when the user asked that person, and a program says no yes.
    [PlanningFact]
    public async Task OnlySomebodyWhomTheUserAskedConfirms()
    {
        await using var way = await Start(database);
        var (app, ana, mailbox) = (way.App, way.Owner, way.Mailbox);
        var visit = await ana.Event("Visit", Tomorrow);
        var thread = await way.Writes("Sam", Event, visit, "Will you come on Tuesday at 2?");
        var question = mailbox.Sent[^1];

        (string From, string Text, (string, string)[] Headers)[] others =
        [
            // Sam's own program answers, a server gives the message back, and somebody whom Sam showed it writes.
            (Sam, "CONFIRM", [("Auto-Submitted", "auto-replied")]),
            ("Sam's assistant <sam@example.test>", "CONFIRM", [("X-Autoreply", "yes")]),
            ("Mail Delivery Subsystem <mailer-daemon@example.test>", "CONFIRM", []),
            (Lee, "CONFIRM", []),
            ("Sam Guest <sam@other.example.test>", "CONFIRM", []),
        ];
        foreach (var (from, text, headers) in others)
        {
            var mail = mailbox.Receives(from, "Re: About the visit", text, question, headers: headers);
            await app.Look();
            Assert.Equal(thread, (await ana.Message(mail))!.ThreadId);
            Assert.Null((await ana.Thread(thread)).Thread.ConfirmedUtc);
        }

        // Sam asked something and quoted the word that the message named.
        var asked = mailbox.Receives(Sam, "Re: About the visit", "Can Lee come too?\n\n> CONFIRM", question);
        await app.Look();
        Assert.Null((await ana.Thread(thread)).Thread.ConfirmedUtc);
        Assert.Equal(MessageResults.Filed, (await ana.Message(asked))!.Outcomes.Single(Reply).Status);

        var yes = mailbox.Receives(Sam, "Re: About the visit", "Confirm", asked);
        await app.Look();
        Assert.NotNull((await ana.Thread(thread)).Thread.ConfirmedUtc);
        Assert.Equal(MessageResults.Confirmed, (await ana.Message(yes))!.Outcomes.Single(Reply).Status);
        Assert.Empty(app.OpenAi.Prompts);

        // The appointment moved. A yes to the time that Sam knows says nothing about the new one.
        await ana.Change(visit, item =>
            item with
            {
                StartUtc = Tomorrow.AddDays(1),
                EndUtc = Tomorrow.AddDays(1).AddHours(1),
            }
        );
        await app.Tick();
        var late = mailbox.Receives(Sam, "Re: About the visit", "Confirm", asked);
        await app.Look();
        Assert.Equal(MessageResults.Filed, (await ana.Message(late))!.Outcomes.Single(Reply).Status);

        static bool Reply(MessageOutcomeDto step) => step.Stage == MessageStages.Reply;
    }

    // A reminder arrives in the mailbox that sent it. It is no new message, and nobody answers it but the user.
    [PlanningFact]
    public async Task AReminderIsNoMessageThatCameIn()
    {
        await using var way = await Start(database);
        var (app, ana, mailbox) = (way.App, way.Owner, way.Mailbox);
        await ana.Sorts(MessageChannels.Email);
        var (_, reminder) = await Reminded(way, "Pay the rent");
        await app.Look();
        Assert.Contains("INBOX", reminder.Labels);
        Assert.Null(await ana.Taken(reminder));
        var thread = await ana.Thread(reminder);
        Assert.Equal(
            (ConversationEntry.Personal, 1, 0),
            (thread.Thread.Kind, thread.Messages.Length, thread.Thread.Unread)
        );

        // A program of the user answers everything, also this.
        var away = mailbox.Writes(
            mailbox.Address,
            "Re: Reminder: Pay the rent",
            "Done with work until Monday",
            reminder
        );
        away.Headers.Add(("Auto-Submitted", "auto-replied"));
        await app.Look();
        Assert.Equal(1, await way.Reminders());
        Assert.Empty(app.OpenAi.Prompts);
        await using var db = app.Db(ana.Id);
        Assert.Equal(1, await db.Conversations.CountAsync());
    }
}
