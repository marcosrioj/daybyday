using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// Texts in a person's own words, which OpenAI reads for the people who turn that on. The fake says what the test tells it to
// say, so these tests are about what DayByDay asks, what it accepts as an answer and what it does with it.
[Collection("planning")]
public sealed class SmsReadingTests(PlanningDatabase database)
{
    private const string Ana = "+14165550110";
    private const string Ben = "+14165550111";
    private const string Sam = "+15145550120";
    private const string Lee = "+15145550121";
    private const string Nothing =
        "DayByDay: your text changed nothing and went to nobody. Open DayByDay to see why.";

    private static readonly DateTimeOffset Tomorrow = MessageHarness.Morning.AddHours(28);

    // What OpenAI answers next about a text of the owner, and about a text of another person.
    private static void Owner(
        MessageHarness app,
        string action,
        int? entry,
        int? minutes = null,
        string? words = null
    ) =>
        app.OpenAi.Outputs.Enqueue(
            JsonSerializer.Serialize(
                new
                {
                    action,
                    entry,
                    minutes,
                    words,
                }
            )
        );

    private static void Person(MessageHarness app, string action, int? entry) =>
        app.OpenAi.Outputs.Enqueue(JsonSerializer.Serialize(new { action, entry }));

    private static async Task<MessageOwner> Reader(MessageHarness app, string phone)
    {
        var owner = await app.Owner(phone);
        await owner.Reads();
        return owner;
    }

    // Asks for a reminder of a task whose own reminder is due in a minute, and lets it go out.
    private static async Task<string> Chore(MessageHarness app, MessageOwner owner, string title)
    {
        var task = await owner.Todo(title, new(2026, 12, 28));
        var item = await owner.Todo(task);
        await app.As<ITasksService, string>(owner.Id, service =>
            service.Update(
                task,
                new TaskUpdateRequestDto(
                    item.Etag,
                    item.ListId,
                    title,
                    "",
                    item.DueDate,
                    false,
                    Reminders: [new TaskReminderDto(app.Clock.Now.AddMinutes(1))]
                ),
                default
            )
        );
        await owner.Remind(ConversationEntry.Task, task);
        await app.Pass(TimeSpan.FromMinutes(2));
        Assert.Contains(title, (await owner.Last(Ana)).Text);
        return task;
    }

    // Invites two people and lets both of them ask something. The conversation of the second one is the newest.
    private static async Task<(Guid Sam, Guid Lee)> Questions(MessageHarness app, MessageOwner ana)
    {
        var sam = await ana.Friend("Sam Guest", Sam);
        var lee = await ana.Friend("Lee Guest", Lee);
        var lunch = await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        var walk = await ana.Invite(await ana.Event("Walk", Tomorrow.AddHours(3)), lee);
        await app.Settle();
        await ana.Says("Could we do 3 pm?", sam);
        await app.Settle();
        await ana.Says("Can my dog come?", lee);
        await app.Settle();
        app.OpenAi.Prompts.Clear();
        return (lunch.ThreadId, walk.ThreadId);
    }

    // ---- the owner's own texts ----

    [PlanningFact]
    public async Task OwnWordsCompleteATaskOrRepeatItsReminder()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Reader(app, Ana);
        var rent = await Chore(app, ana, "Pay the rent");
        Owner(app, "snooze", 1, minutes: 120);
        await ana.Says("de novo em duas horas");
        Assert.False((await ana.Todo(rent)).Completed);
        await app.Pass(TimeSpan.FromMinutes(119));
        Assert.Single(await ana.Letters());
        await app.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal(2, (await ana.Letters()).Length);
        // The word alone needs a number of minutes. With other words behind it, they are read together.
        Owner(app, "snooze", 1, minutes: 60);
        await ana.Says("SNOOZE an hour");
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Equal(3, (await ana.Letters()).Length);

        Owner(app, "done", 1);
        await ana.Says("j\u00e1 paguei, pode marcar");
        Assert.True((await ana.Todo(rent)).Completed);
        // There was only one thing that it could be about, so the phone needs no word about it.
        Assert.Equal(3, (await ana.Letters()).Length);
        // The conversation says who understood the text.
        var thread = await ana.Thread(Assert.Single((await ana.Threads()).Items).Id);
        Assert.Equal(
            [(MessageEntry.Snooze, "OpenAI"), (MessageEntry.Snooze, "OpenAI"), (MessageEntry.Done, "OpenAI")],
            thread
                .Messages.Where(message => message.Direction == MessageEntry.In)
                .Select(message => (message.Kind, message.Agent))
        );
        Assert.Equal(3, app.OpenAi.Prompts.Count);
        Assert.Contains(
            "1. Reminder about the task \"Pay the rent\", Mon, Dec 28.",
            app.OpenAi.Prompts[0].Input
        );
        // The words with one meaning need nobody to understand them, and nothing is left that a text could be about.
        await ana.Says("DONE");
        await ana.Says("obrigada");
        Assert.Equal(3, app.OpenAi.Prompts.Count);
        Assert.Equal(["nothing_waits"], await ana.Reasons());
    }

    [PlanningFact]
    public async Task AmongSeveralRemindersThePhoneLearnsWhichOneItWas()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Reader(app, Ana);
        var rent = await Chore(app, ana, "Pay the rent");
        var bank = await Chore(app, ana, "Call the bank");
        await ana.Says("DONE");
        // The word alone says no more to OpenAI than to DayByDay.
        Assert.Empty(app.OpenAi.Prompts);
        Assert.Equal(["several"], await ana.Reasons());
        Assert.Equal(Nothing, (await ana.Last(Ana)).Text);

        Owner(app, "done", 2);
        await ana.Says("The rent is paid");
        Assert.True((await ana.Todo(rent)).Completed);
        Assert.False((await ana.Todo(bank)).Completed);
        Assert.Equal("DayByDay: complete: Pay the rent - Mon, Dec 28.", (await ana.Last(Ana)).Text);

        var visit = await ana.Event("Dentist", app.Clock.Now.AddMinutes(50));
        await ana.Remind(ConversationEntry.Event, visit);
        await app.Tick();
        Owner(app, "snooze", 1, minutes: 20);
        await ana.Says("remind me of the dentist in twenty minutes");
        Assert.StartsWith("DayByDay: you get this reminder again Mon, Dec 28, ", (await ana.Last(Ana)).Text);
        Assert.EndsWith(": Dentist - Mon, Dec 28, 10:54 am.", (await ana.Last(Ana)).Text);
        // Without titles on the phone the answer names none.
        await ana.Choose(settings => settings with { Previews = false });
        Owner(app, "done", 2);
        await ana.Says("I called the bank");
        Assert.True((await ana.Todo(bank)).Completed);
        Assert.Equal("DayByDay: complete: a task for Mon, Dec 28.", (await ana.Last(Ana)).Text);
    }

    [PlanningFact]
    public async Task AnAnswerReachesThePersonWhoIsMeantInTheUsersOwnWords()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Reader(app, Ana);
        var (sam, lee) = await Questions(app, ana);
        Owner(app, "answer", 2, words: "3 pm works, see you there");
        await ana.Says("Tell Sam that 3 pm works, see you there");
        Assert.Equal("Ana Sample: 3 pm works, see you there", (await ana.Last(Sam)).Text);
        Assert.StartsWith("Ana Sample: your appointment", (await ana.Last(Lee)).Text);
        Assert.Equal(
            "DayByDay: your answer goes to Sam Guest about Tue, Dec 29, 2:00 pm.",
            (await ana.Last(Ana)).Text
        );
        // The conversation keeps what the user wrote and what went out.
        // The clock of the test stands still between them, so they are compared by kind.
        var said = (await ana.Thread(sam)).Messages.TakeLast(3).OrderBy(message => message.Kind);
        Assert.Equal(
            [
                (MessageEntry.Reply, "Tell Sam that 3 pm works, see you there", "OpenAI"),
                (
                    MessageEntry.Result,
                    "DayByDay: your answer goes to Sam Guest about Tue, Dec 29, 2:00 pm.",
                    null
                ),
                (MessageEntry.Text, "Ana Sample: 3 pm works, see you there", null),
            ],
            said.Select(message => (message.Kind, message.Text, message.Agent))
        );
        Assert.False((await ana.Thread(sam)).Thread.NeedsReview);
        Assert.True((await ana.Thread(lee)).Thread.NeedsReview);

        var prompt = Assert.Single(app.OpenAi.Prompts);
        Assert.Contains("1. Conversation with \"Lee Guest\" about the event \"Walk\"", prompt.Input);
        Assert.Contains("2. Conversation with \"Sam Guest\" about the event \"Lunch\"", prompt.Input);
        Assert.Contains("   Person: Could we do 3 pm?\n", prompt.Input);
        foreach (var phone in new[] { Ana[2..], Sam[2..], Lee[2..], Sam[^4..], Lee[^4..] })
        {
            Assert.DoesNotContain(phone, prompt.Input);
        }
    }

    // OpenAI only points. It writes no word that another person reads, and a doubt is a no.
    [PlanningFact]
    public async Task NothingHappensWhenOpenAiIsUnsureOrWritesItself()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Reader(app, Ana);
        var rent = await Chore(app, ana, "Pay the rent");
        await Questions(app, ana);
        var before = (await ana.Letters()).Count(letter => letter.To != Ana);
        // The rent is entry 3 in this list.
        Owner(app, "none", null);
        Owner(app, "none", 1);
        Owner(app, "answer", 1, words: "Yes, dogs are welcome!");
        Owner(app, "answer", 1);
        Owner(app, "answer", 3, words: "yes");
        Owner(app, "answer", 9, words: "yes");
        Owner(app, "done", 1);
        Owner(app, "snooze", 3);
        Owner(app, "snooze", 3, minutes: 2);
        Owner(app, "confirm", 1);
        Owner(app, "delete", 3);
        for (var count = 0; count < 11; count++)
        {
            await ana.Says("hm, yes");
        }
        Assert.Equal(11, app.OpenAi.Prompts.Count);
        Assert.Equal(before, (await ana.Letters()).Count(letter => letter.To != Ana));
        Assert.False((await ana.Todo(rent)).Completed);
        Assert.Equal(
            Enumerable.Repeat("unclear", 11),
            (await ana.Reviews()).Select(message => message.Reason)
        );
        Assert.Equal(Nothing, (await ana.Last(Ana)).Text);
        // The same entry with an action that fits it does something, so the test above says something.
        Owner(app, "done", 3);
        await ana.Says("hm, yes");
        Assert.True((await ana.Todo(rent)).Completed);
    }

    // Somebody who counts on OpenAI also writes to DayByDay itself, so without it no text goes to the person who waits.
    [PlanningFact]
    public async Task ATextThatOpenAiDidNotReadGoesToNobody()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Reader(app, Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.Settle();
        Person(app, "message", 1);
        await ana.Says("Could we do 3 pm?", sam);
        await app.Settle();
        app.OpenAi.Prompts.Clear();

        var ready = app.OpenAi.Current;
        app.OpenAi.Current = ready with { Sms = new(false, "openai_model_required", null, null) };
        await ana.Says("tell him yes");
        Assert.Empty(app.OpenAi.Prompts);
        app.OpenAi.Current = ready;
        app.OpenAi.Failure = new ApiErrorException("openai_unavailable", 502);
        await ana.Says("tell him yes");
        app.OpenAi.Failure = null;
        app.OpenAi.Outputs.Enqueue("no JSON");
        await ana.Says("tell him yes");
        // One request for each text. A failure can have cost something, so nobody asks again.
        await app.Pass(TimeSpan.FromHours(1));
        await app.Settle();
        Assert.Equal(2, app.OpenAi.Prompts.Count);
        Assert.Equal(
            ["openai_invalid_output", "openai_unavailable", "openai_model_required"],
            (await ana.Reviews()).Select(message => message.Reason)
        );
        Assert.Single(await ana.Letters(), letter => letter.To == Sam);
        Assert.Equal(3, (await ana.Letters()).Count(letter => letter.Kind == MessageEntry.Result));

        // The number of texts that OpenAI reads in a day has an end too.
        await using var db = app.Db();
        Assert.Equal(
            1,
            await db
                .Counters.Where(row => row.Kind == "reading")
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Count, 200))
        );
        await ana.Says("tell him yes");
        Assert.Equal("reading_limit", (await ana.Reviews())[0].Reason);
        Assert.Equal(2, app.OpenAi.Prompts.Count);

        // Without OpenAI the user writes to the one person who waits, and to nobody else.
        await ana.Reads(false);
        await ana.Says("Yes, 3 pm works");
        Assert.Equal("Ana Sample: Yes, 3 pm works", (await ana.Last(Sam)).Text);
        Assert.Equal(2, app.OpenAi.Prompts.Count);
    }

    // ---- the texts of other people ----

    [PlanningFact]
    public async Task ThePersonsWordsFindTheirConversationAndCanConfirm()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Reader(app, Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lee = await ana.Friend("Lee Guest", Lee);
        var lunch = await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.Settle();
        var walk = await ana.Invite(await ana.Event("Walk", Tomorrow.AddHours(3)), sam);
        await ana.Invite(await ana.Event("Secret dinner", Tomorrow.AddHours(5)), lee);
        await app.Settle();

        Person(app, "confirm", 2);
        await ana.Says("Sim, estarei no almo\u00e7o", sam);
        var thread = await ana.Thread(lunch.ThreadId);
        Assert.NotNull(thread.Thread.ConfirmedUtc);
        var said = thread.Messages.Single(message => message.Direction == MessageEntry.In);
        Assert.Equal((MessageEntry.Confirm, "OpenAI"), (said.Kind, said.Agent));
        Assert.Equal("DayByDay: Sam Guest confirmed Tue, Dec 29, 2:00 pm.", Introduced(await ana.Last(Ana)));
        Person(app, "message", 2);
        await ana.Says("Is there parking at the restaurant?", sam);
        Assert.Contains("wrote about Tue, Dec 29, 2:00 pm: \"Is there parking", (await ana.Last(Ana)).Text);
        Assert.Null((await ana.Thread(walk.ThreadId)).Thread.ConfirmedUtc);
        Assert.DoesNotContain((await ana.Thread(walk.ThreadId)).Messages, message =>
            message.Direction == MessageEntry.In
        );

        // Only the conversations with the writer are in the question, and no phone.
        Assert.Equal(2, app.OpenAi.Prompts.Count);
        Assert.All(app.OpenAi.Prompts, prompt =>
        {
            Assert.Contains("1. Conversation with \"Sam Guest\" about the event \"Walk\"", prompt.Input);
            Assert.DoesNotContain("Secret", prompt.Input);
            Assert.DoesNotContain("Lee", prompt.Input);
            Assert.DoesNotContain(Sam[2..], prompt.Input);
        });

        // Without a certain answer the words wait in the conversation in which the user wrote last.
        Person(app, "none", null);
        await ana.Says("Hello?", sam);
        app.OpenAi.Failure = new ApiErrorException("openai_quota", 429);
        await ana.Says("Hello again?", sam);
        app.OpenAi.Failure = null;
        Assert.Equal(
            [("Hello?", null), ("Hello again?", null)],
            (await ana.Thread(walk.ThreadId))
                .Messages.Where(message => message.Direction == MessageEntry.In)
                .Select(message => (message.Text, message.Agent))
        );
        Assert.Empty(await ana.Reviews());

        // CONFIRM needs nobody once only one appointment is left.
        var asked = app.OpenAi.Prompts.Count;
        await ana.Says("CONFIRM", sam);
        Assert.NotNull((await ana.Thread(walk.ThreadId)).Thread.ConfirmedUtc);
        Assert.Equal(asked, app.OpenAi.Prompts.Count);

        static string Introduced(MessageHarness.Letter letter) =>
            letter.Text.Replace(" Reply STOP to opt out.", "", StringComparison.Ordinal);
    }

    // A person confirms what the last message told them, whatever OpenAI makes of their words.
    [PlanningFact]
    public async Task NobodyConfirmsATimeThatTheyWereNotTold()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Reader(app, Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var visit = await ana.Event("Lunch", Tomorrow);
        var sent = await ana.Invite(visit, sam);
        await app.Settle();
        await ana.Change(visit, item =>
            item with
            {
                StartUtc = Tomorrow.AddHours(1),
                EndUtc = Tomorrow.AddHours(2),
            }
        );
        Person(app, "confirm", 1);
        await ana.Says("Yes, see you there", sam);
        Assert.Null((await ana.Thread(sent.ThreadId)).Thread.ConfirmedUtc);
        // There was one conversation and nothing that could be confirmed, so nobody was asked.
        Assert.Empty(app.OpenAi.Prompts);
        app.OpenAi.Outputs.Clear();

        // An action of the owner means nothing from another person.
        await ana.Answer(sent.ThreadId, "It is at 3 pm now");
        await app.Settle();
        Person(app, "done", 1);
        await ana.Says("done", sam);
        var thread = await ana.Thread(sent.ThreadId);
        Assert.Null(thread.Thread.ConfirmedUtc);
        Assert.Equal(
            (MessageEntry.Answer, "done"),
            (thread.Messages.Last(Inbound).Kind, thread.Messages.Last(Inbound).Text)
        );
        Assert.False((await ana.Event(visit)).Completed);
        Person(app, "confirm", 1);
        await ana.Says("Fine, see you at 3", sam);
        Assert.NotNull((await ana.Thread(sent.ThreadId)).Thread.ConfirmedUtc);

        static bool Inbound(MessageDto message) => message.Direction == MessageEntry.In;
    }

    // The other tasks and events of a conversation help to find it. What a text does is about the first one, as it is without
    // them.
    [PlanningFact]
    public async Task LinkedRecordsHelpToFindTheConversationAndChangeNothingElse()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Reader(app, Ana);
        var (first, second) = await Questions(app, ana);
        var cheese = await ana.Todo("Buy cheese", new(2026, 12, 30));
        var talk = await ana.Event("Talk", Tomorrow.AddHours(6));
        await ana.Link(first, ConversationEntry.Task, cheese);
        await ana.Link(first, ConversationEntry.Event, talk);

        Owner(app, "answer", 2, words: "brie please");
        await ana.Says("About the cheese: brie please");
        Assert.Equal("Ana Sample: brie please", (await ana.Last(Sam)).Text);
        Assert.StartsWith("Ana Sample: your appointment", (await ana.Last(Lee)).Text);
        await app.Settle();
        var guest = (await ana.Thread(first)).Thread.ParticipantId!.Value;
        Person(app, "message", 1);
        await ana.Says("Two hundred grams?", guest);
        Assert.Equal("Two hundred grams?", (await ana.Thread(first)).Thread.LastText);
        Person(app, "confirm", 1);
        await ana.Says("Good, see you tomorrow", guest);

        // The lunch is confirmed. The task is not done, and nothing about the other records changed.
        Assert.NotNull((await ana.Thread(first)).Thread.ConfirmedUtc);
        Assert.Null((await ana.Thread(second)).Thread.ConfirmedUtc);
        Assert.False((await ana.Todo(cheese)).Completed);
        Assert.False((await ana.Event(talk)).Completed);
        Assert.Equal(3, app.OpenAi.Prompts.Count);
        Assert.All(app.OpenAi.Prompts, prompt =>
        {
            Assert.Contains(
                "Conversation with \"Sam Guest\" about the event \"Lunch\", Tue, Dec 29, 2:00 pm."
                    + " Also linked: task \"Buy cheese\", event \"Talk\". Last sent: ",
                prompt.Input
            );
            Assert.DoesNotContain(cheese, prompt.Input);
            Assert.DoesNotContain(talk, prompt.Input);
        });
        // The conversation with Lee has no link, so its entry is what it was.
        Assert.Contains(
            "1. Conversation with \"Lee Guest\" about the event \"Walk\", Tue, Dec 29, 5:00 pm. Last sent: ",
            app.OpenAi.Prompts[0].Input
        );
    }

    // ---- who decides that OpenAI reads ----

    [PlanningFact]
    public async Task OpenAiReadsOnlyForTheUserWhoTurnedItOn()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var ben = await Reader(app, Ben);
        Assert.Equal("disabled", (await ana.Ai("sms")).Of("replies").State);
        Assert.Equal("enabled", (await ben.Ai("sms")).Of("replies").State);
        var hers = await ana.Friend("Sam Guest", Sam);
        var his = await ben.Friend("Samuel", Sam);
        await ana.Invite(await ana.Event("Private lunch", Tomorrow), hers);
        await ben.Invite(await ben.Event("Training", Tomorrow), his);
        await app.Settle();
        await ana.Says("Where is it?", hers);
        Assert.Empty(app.OpenAi.Prompts);
        Person(app, "message", 1);
        await ben.Says("Where is it?", his);
        var prompt = Assert.Single(app.OpenAi.Prompts);
        Assert.Contains("Training", prompt.Input);
        Assert.DoesNotContain("Private", prompt.Input);

        // It is a setting and no consent to a message, and the history of the settings shows it.
        await using var db = app.Db(ben.Id);
        Assert.Equal(5, await db.Consents.CountAsync(row => row.ParticipantId == null));
        var entry = (await app.Activity(ben.Id)).Items.First(item => item.Action == "messages_ai_update");
        var changes = await app.As<IActivityService, ActivityPageDto>(ben.Id, service =>
            service.List(0, 1, null, null, null, entry.Id, default, includeChanges: true)
        );
        Assert.Contains(
            new ActivityChangeDto("Understand replies", "As in the wider setting", "On"),
            Assert.Single(changes.Items).Changes!
        );

        // Another phone starts without it, like every other choice.
        app.Caller.SignedInUtc = app.Clock.Now;
        Assert.True(await ben.Prove(await ben.Ask("+14165550119")));
        Assert.Equal(
            ("disabled", null),
            ((await ben.Ai("sms")).Of("replies").State, (await ben.Ai("sms")).AllowedUtc)
        );
    }
}
