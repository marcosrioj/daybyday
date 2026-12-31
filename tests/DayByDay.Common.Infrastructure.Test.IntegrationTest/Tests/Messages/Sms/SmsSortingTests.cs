using System.Text.Json;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// What OpenAI may do with a text in the planner: add a task or an event, link the conversation, and suggest a change that
// waits for the user. The fake says what the test tells it to say, so these tests are about what DayByDay asks, what it
// accepts as an answer and what it does with it.
[Collection("planning")]
public sealed class SmsSortingTests(PlanningDatabase database)
{
    private const string Ana = "+14165550110";
    private const string Ben = "+14165550111";
    private const string Sam = "+15145550120";
    private const string Somebody = "+15145550129";
    private const string Todo = ConversationEntry.Task;
    private const string Event = ConversationEntry.Event;
    private const string Nothing =
        "DayByDay: your text changed nothing and went to nobody. Open DayByDay to see why.";

    // Tuesday at two in the afternoon in Toronto.
    private static readonly DateTimeOffset Tomorrow = MessageHarness.Morning.AddHours(28);

    // What OpenAI answers next.
    private static void Decides(
        MessageHarness app,
        string decision,
        int? entry = null,
        string title = "",
        string notes = "",
        string? date = null,
        string? start = null,
        string? end = null,
        string? location = null
    ) =>
        app.OpenAi.Outputs.Enqueue(
            JsonSerializer.Serialize(
                new
                {
                    decision,
                    entry,
                    title,
                    notes,
                    date,
                    start_time = start,
                    end_time = end,
                    location,
                }
            )
        );

    private static async Task<MessageOwner> Sorter(MessageHarness app, string phone)
    {
        var owner = await app.Owner(phone);
        await owner.Sorts();
        return owner;
    }

    private static async Task<MessageThreadSummaryDto> Only(MessageOwner owner) =>
        Assert.Single((await owner.Threads()).Items);

    // The last text that arrived in a conversation.
    private static async Task<MessageDto> Text(MessageOwner owner, Guid thread) =>
        (await owner.Thread(thread)).Messages.Last(message => message.Direction == MessageEntry.In);

    private static Task<bool> Decide(MessageOwner owner, MessageDto text, bool apply) =>
        owner.Do(service =>
            service.DecideSuggestion(text.Id, new(apply, text.Effect!.Change?.Version), default)
        );

    // ---- adding ----

    [PlanningFact]
    public async Task ATextBecomesAnEventWithoutAnybodyBeingTold()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        await ana.Event("Private lunch", Tomorrow);
        Decides(
            app,
            "event",
            title: "Dentist",
            notes: "Bring the insurance card. Details: https://example.test/a?token=secret",
            date: "2027-01-08",
            start: "15:00",
            end: "15:45",
            location: "12 Main Street"
        );
        await ana.Hears(Somebody, "Your dentist appointment is Jan 8 at 3 pm, 12 Main Street");
        var free = await Only(ana);
        var link = Assert.Single(free.Links);
        var start = new DateTimeOffset(2027, 1, 8, 20, 0, 0, TimeSpan.Zero);
        Assert.Equal((Event, "Dentist", start), (link.ItemKind, link.Title, link.StartUtc));
        var added = await ana.Event(link.ItemId);
        Assert.Equal(
            ("Dentist", start, start.AddMinutes(45), MessageHarness.Zone, "12 Main Street"),
            (added.Title, added.StartUtc, added.EndUtc, added.Zone, added.Location)
        );
        // A link of somebody whom nobody checked stays in the message.
        Assert.Equal("Bring the insurance card. Details:", added.Description);
        var text = await Text(ana, free.Id);
        Assert.Equal(
            (MessageEntry.Created, Event, link.ItemId, "Dentist", start, null, false),
            (
                text.Effect!.Outcome,
                text.Effect.ItemKind,
                text.Effect.ItemId,
                text.Effect.Title,
                text.Effect.StartUtc,
                text.Effect.Change,
                text.NeedsReview
            )
        );
        // It is new on the page, and it waits for nothing. No phone rings.
        Assert.Equal((1, false), (free.Unread, free.NeedsReview));
        Assert.Empty(await ana.Letters());
        Assert.Contains("event_create", await ana.Actions());
        Assert.Equal(
            free.Id,
            Assert.Single((await ana.Threads(new(ItemKind: Event, ItemId: link.ItemId))).Items).Id
        );

        // OpenAI got the text and the planner, and neither the number nor an ID.
        var prompt = Assert.Single(app.OpenAi.Prompts);
        Assert.Equal((OpenAiUse.Sms, "sms_planner_v1"), (prompt.Use, prompt.SchemaName));
        Assert.Contains("Writer: another person without a name\n", prompt.Input);
        Assert.Contains("1. Event \"Private lunch\", 2026-12-29 14:00 (Tuesday) to 15:00\n", prompt.Input);
        Assert.Contains("Your dentist appointment is Jan 8", prompt.Input);
        Assert.DoesNotContain("0129", prompt.Input);

        // Taking the event away takes nothing of the conversation.
        await ana.DeleteEvent(link.ItemId);
        text = await Text(ana, free.Id);
        Assert.Equal((MessageEntry.Created, null), (text.Effect!.Outcome, text.Effect.Title));
        Assert.Empty((await Only(ana)).Links);
    }

    [PlanningFact]
    public async Task ATextBecomesATaskWithTheWordsThatHaveNoOtherPlace()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        Decides(
            app,
            "task",
            title: "Send Sam the signed lease",
            notes: "He needs it before 5 pm",
            date: "2026-12-30",
            location: "Office on Main Street"
        );
        await ana.Hears(Somebody, "It is Sam. Please send me the signed lease by Wednesday 5 pm");
        var free = await Only(ana);
        var link = Assert.Single(free.Links);
        var task = await ana.Todo(link.ItemId);
        Assert.Equal(
            (
                "Send Sam the signed lease",
                new DateOnly(2026, 12, 30),
                "He needs it before 5 pm\nOffice on Main Street",
                false
            ),
            (task.Title, task.DueDate, task.Description, task.Completed)
        );
        // An appointment without a date cannot be in the calendar, and it can still be done.
        Decides(app, "event", title: "Meet the plumber");
        await ana.Hears(Somebody, "The plumber wants to meet you");
        Assert.Equal(Todo, (await Text(ana, free.Id)).Effect!.ItemKind);
        Assert.Equal(2, (await Only(ana)).Links.Length);
        // The second question had the first task in it, as one of the conversation, and what was said before.
        Assert.Contains(
            "1. Task \"Send Sam the signed lease\", due 2026-12-30, of this conversation\n",
            app.OpenAi.Prompts[1].Input
        );
        Assert.Contains(
            "Earlier messages:\n\"\"\"\nWriter: It is Sam. Please send me",
            app.OpenAi.Prompts[1].Input
        );
        // The same message is never sorted twice.
        await app.Settle();
        Assert.Equal((2, 2), (app.OpenAi.Prompts.Count, (await ana.Todos()).Length));
    }

    // ---- what exists already ----

    [PlanningFact]
    public async Task WhatThePlannerHasIsLinkedAndNotAddedAgain()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        var dentist = await ana.Event("Dentist appointment", Tomorrow);
        // OpenAI did not notice that the event exists.
        Decides(app, "event", title: "Dentist appointment", date: "2026-12-29", start: "14:00");
        await ana.Hears(Somebody, "Reminder: dentist appointment tomorrow at 2 pm");
        Assert.Single(await ana.Events("Dentist appointment"));
        var free = await Only(ana);
        Assert.Equal(dentist, Assert.Single(free.Links).ItemId);
        Assert.Equal(
            (MessageEntry.Linked, dentist),
            ((await Text(ana, free.Id)).Effect!.Outcome, (await Text(ana, free.Id)).Effect!.ItemId)
        );

        // The conversation has it now, so another text about it is worth no word.
        Decides(app, "link", entry: 1);
        await ana.Hears(Somebody, "Reply to confirm your visit");
        Assert.Null((await Text(ana, free.Id)).Effect);
        Assert.Single((await Only(ana)).Links);

        // Something else with the same name on another day is new.
        Decides(app, "event", title: "Dentist appointment", date: "2027-02-02", start: "09:00");
        await ana.Hears(Somebody, "Your next dentist appointment is Feb 2 at 9 am");
        Assert.Equal(2, (await ana.Events("Dentist appointment")).Length);
        Assert.Equal(2, (await Only(ana)).Links.Length);
    }

    // A conversation about an appointment is about nothing else because of a text that names it.
    [PlanningFact]
    public async Task InAConversationAboutAnAppointmentOnlySomethingElseIsWorthAWord()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var walk = await ana.Event("Walk", Tomorrow.AddHours(3));
        var sent = await ana.Invite(lunch, sam);
        await app.Settle();
        Reads(app, "message", 1);
        Decides(app, "link", entry: 1);
        await ana.Says("I look forward to it", sam);
        Assert.Null((await Text(ana, sent.ThreadId)).Effect);
        Reads(app, "message", 1);
        Decides(app, "link", entry: 2);
        await ana.Says("Is the walk still on?", sam);
        Assert.Equal(
            (MessageEntry.Linked, walk),
            (
                (await Text(ana, sent.ThreadId)).Effect!.Outcome,
                (await Text(ana, sent.ThreadId)).Effect!.ItemId
            )
        );
        var thread = (await ana.Thread(sent.ThreadId)).Thread;
        Assert.Equal((lunch, walk), (thread.ItemId, Assert.Single(thread.Links).ItemId));
        Assert.Contains("Writer: another person, \"Sam Guest\"\n", app.OpenAi.Prompts[^1].Input);
        Assert.Contains("Entries:\n\"\"\"\n1. Event \"Lunch\"", app.OpenAi.Prompts[^1].Input);
        Assert.Contains("User: Ana Sample: your appointment", app.OpenAi.Prompts[^1].Input);

        // A confirmation is certain and is about nothing else, so nobody looks at it again.
        var asked = app.OpenAi.Prompts.Count;
        await ana.Says("CONFIRM", sam);
        Assert.NotNull((await ana.Thread(sent.ThreadId)).Thread.ConfirmedUtc);
        Assert.Equal(asked, app.OpenAi.Prompts.Count);
    }

    private static void Reads(MessageHarness app, string action, int? entry) =>
        app.OpenAi.Outputs.Enqueue(JsonSerializer.Serialize(new { action, entry }));

    // ---- a change waits for the user ----

    [PlanningFact]
    public async Task AChangeHappensOnlyAfterTheUserSaysYes()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        var ben = await app.Owner(Ben);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var sent = await ana.Invite(lunch, sam);
        await app.Settle();
        Reads(app, "message", 1);
        Decides(app, "change", entry: 1, start: "16:00", location: "Cafe Nord", notes: "Bring the tickets");
        await ana.Says("Could we do 4 pm at Cafe Nord? And bring the tickets", sam);
        await app.Settle();
        // Nothing happened yet. The page shows what is now and what would be.
        Assert.Equal((Tomorrow, ""), ((await ana.Event(lunch)).StartUtc, (await ana.Event(lunch)).Location));
        var text = await Text(ana, sent.ThreadId);
        Assert.True(text.NeedsReview);
        Assert.Equal(
            (MessageEntry.Suggested, lunch, "Lunch", Tomorrow, Tomorrow.AddHours(1), ""),
            (
                text.Effect!.Outcome,
                text.Effect.ItemId,
                text.Effect.Title,
                text.Effect.StartUtc,
                text.Effect.EndUtc,
                text.Effect.Location
            )
        );
        Assert.Equal(
            new MessageChangeDto(
                (await ana.Event(lunch)).Etag,
                Tomorrow.AddHours(2),
                Tomorrow.AddHours(3),
                null,
                "Cafe Nord",
                "Bring the tickets"
            ),
            text.Effect.Change
        );
        Assert.True((await ana.Thread(sent.ThreadId)).Thread.NeedsReview);

        // Only the user decides, and only about what they saw.
        await MessageHarness.Refused("message_missing", 404, () => Decide(ben, text, true));
        await MessageHarness.Refused("message_missing", 404, () =>
            ana.Do(service => service.DecideSuggestion(Guid.NewGuid(), new(true), default))
        );
        await MessageHarness.Refused("revision_conflict", 409, () =>
            ana.Do(service => service.DecideSuggestion(text.Id, new(true), default))
        );
        var letters = (await ana.Letters()).Length;
        Assert.True(await Decide(ana, text, true));
        var moved = await ana.Event(lunch);
        Assert.Equal(
            (Tomorrow.AddHours(2), Tomorrow.AddHours(3), "Cafe Nord", "Bring the tickets"),
            (moved.StartUtc, moved.EndUtc, moved.Location, moved.Description)
        );
        text = await Text(ana, sent.ThreadId);
        Assert.Equal(
            (MessageEntry.Applied, null, false),
            (text.Effect!.Outcome, text.Effect.Change, text.NeedsReview)
        );
        // The person is told by the user and by nobody else.
        Assert.Equal(letters, (await ana.Letters()).Length);
        await MessageHarness.Refused("message_suggestion_closed", 409, () => Decide(ana, text, false));
        Assert.Contains("event_update", await ana.Actions());
    }

    [PlanningFact]
    public async Task WhatChangedMeanwhileIsLookedAtAgain()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        var visit = await ana.Event("Dentist", Tomorrow);
        var chore = await ana.Todo("Pay the rent", new(2026, 12, 30));
        Decides(app, "change", entry: 1, start: "15:30");
        await ana.Hears(Somebody, "The dentist is late. Please come at 3:30 pm");
        var free = await Only(ana);
        var text = await Text(ana, free.Id);
        // The user gave the event another title in the meantime, so the version that they saw is an old one.
        await ana.Change(visit, item => item with { Title = "Dentist, Dr. Example" });
        await MessageHarness.Refused("revision_conflict", 409, () => Decide(ana, text, true));
        Assert.Equal(Tomorrow, (await ana.Event(visit)).StartUtc);
        text = await Text(ana, free.Id);
        Assert.Equal("Dentist, Dr. Example", text.Effect!.Title);
        // Then they move it by hand. Nothing is left to decide.
        await ana.Change(visit, item =>
            item with
            {
                StartUtc = Tomorrow.AddMinutes(90),
                EndUtc = Tomorrow.AddMinutes(150),
            }
        );
        text = await Text(ana, free.Id);
        Assert.Equal((MessageEntry.Applied, null), (text.Effect!.Outcome, text.Effect.Change));
        await ana.Do(service => service.ChangeThread(free.Id, new(Reviewed: true), default));

        // A suggestion that they do not want goes, and the task stays as it is.
        Decides(app, "change", entry: 2, date: "2027-01-02");
        await ana.Hears(Somebody, "You can pay the rent on January 2");
        text = await Text(ana, free.Id);
        Assert.Equal((MessageEntry.Suggested, chore), (text.Effect!.Outcome, text.Effect.ItemId));
        Assert.Equal(new DateOnly(2027, 1, 2), text.Effect.Change!.Date);
        Assert.True(await Decide(ana, text, false));
        Assert.Equal(new DateOnly(2026, 12, 30), (await ana.Todo(chore)).DueDate);
        Assert.Equal(MessageEntry.Dismissed, (await Text(ana, free.Id)).Effect!.Outcome);
        Assert.False((await Only(ana)).NeedsReview);

        // One for something that is gone can only be dismissed.
        Decides(app, "change", entry: 1, start: "17:00");
        await ana.Hears(Somebody, "And now 5 pm");
        text = await Text(ana, free.Id);
        Assert.NotNull(text.Effect!.Change);
        await ana.DeleteEvent(visit);
        text = await Text(ana, free.Id);
        Assert.Equal(
            (MessageEntry.Suggested, null, null),
            (text.Effect!.Outcome, text.Effect.Title, text.Effect.Change)
        );
        await MessageHarness.Refused("message_record_missing", 404, () => Decide(ana, text, true));
        Assert.True(await Decide(ana, text, false));
    }

    // A repeating event is offered by its next dates, and a change is about one of them.
    [PlanningFact]
    public async Task OnlyTheMeantDateOfARepeatingEventMoves()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        await ana.Event("Yoga", Tomorrow.AddDays(-14), recurrence: "weekly");
        Decides(app, "change", entry: 2, start: "18:00");
        await ana.Hears(Somebody, "Yoga on January 5 starts at 6 pm");
        var prompt = Assert.Single(app.OpenAi.Prompts).Input;
        Assert.Contains(
            "1. Event \"Yoga\", 2026-12-29 14:00 (Tuesday) to 15:00\n"
                + "2. Event \"Yoga\", 2027-01-05 14:00 (Tuesday) to 15:00\n"
                + "3. Event \"Yoga\", 2027-01-12 14:00 (Tuesday) to 15:00\n\"\"\"",
            prompt
        );
        var text = await Text(ana, (await Only(ana)).Id);
        Assert.True(await Decide(ana, text, true));
        Assert.Equal(
            [Tomorrow, Tomorrow.AddDays(7).AddHours(4), Tomorrow.AddDays(14)],
            (await ana.Events("Yoga"))
                .Select(item => item.StartUtc!.Value)
                .Where(start => start >= Tomorrow)
                .Order()
                .Take(3)
        );
    }

    // What came from another calendar and cannot be changed here is linked and nothing more.
    [PlanningFact]
    public async Task AReadOnlyEventIsNeverSuggestedToChange()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        var flight = await ana.Event("Flight to Halifax", Tomorrow);
        await using (var db = PlanningDatabase.Context(app.Database.Source))
        {
            await db
                .Events.IgnoreQueryFilters()
                .Where(row => row.UserId == ana.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.ReadOnly, true));
        }
        Decides(app, "change", entry: 1, start: "17:10");
        await ana.Hears("AirSample", "Your flight to Halifax leaves at 5:10 pm");
        var text = await Text(ana, (await Only(ana)).Id);
        Assert.Equal(
            (MessageEntry.Linked, flight, null),
            (text.Effect!.Outcome, text.Effect.ItemId, text.Effect.Change)
        );
    }

    // ---- the user's own texts ----

    [PlanningFact]
    public async Task TheUsersOwnTextIsANoteAndTheirPhoneSaysWhatBecameOfIt()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        Decides(app, "task", title: "Buy milk", date: "2026-12-29");
        await ana.Says("buy milk tomorrow");
        Assert.Equal(
            "DayByDay: added: Buy milk - Tue, Dec 29. Reply STOP to opt out.",
            (await ana.Last(Ana)).Text
        );
        await app.Settle();
        var notes = await Only(ana);
        Assert.Equal(
            ("personal", null, null, null, 0, false),
            (notes.Kind, notes.ItemKind, notes.Title, notes.Participant, notes.Unread, notes.NeedsReview)
        );
        Assert.Equal("Buy milk", Assert.Single(notes.Links).Title);
        // The list shows what the user wrote, and not the answer to it.
        Assert.Equal(("buy milk tomorrow", "received"), (notes.LastText, notes.LastState));
        var text = await Text(ana, notes.Id);
        Assert.Equal(
            ("buy milk tomorrow", MessageEntry.Note, MessageEntry.Owner, MessageEntry.Created),
            (text.Text, text.Kind, text.Leg, text.Effect!.Outcome)
        );
        Assert.Contains("Writer: the user\n", app.OpenAi.Prompts[0].Input);

        // All notes are in one place. A change of what exists waits here as well.
        var visit = await ana.Event("Dentist", Tomorrow);
        Decides(app, "change", entry: 2, start: "15:00");
        await ana.Says("the dentist is at 3 now");
        Assert.Equal(
            "DayByDay: open DayByDay to confirm the change: Dentist - Tue, Dec 29, 2:00 pm.",
            (await ana.Last(Ana)).Text
        );
        Assert.Equal(Tomorrow, (await ana.Event(visit)).StartUtc);
        Assert.True((await Only(ana)).NeedsReview);
        Assert.True(await Decide(ana, await Text(ana, notes.Id), true));
        Assert.Equal(Tomorrow.AddHours(1), (await ana.Event(visit)).StartUtc);
        Assert.False((await Only(ana)).NeedsReview);
        Decides(app, "link", entry: 2);
        await ana.Says("the dentist has parking");
        Assert.Equal(
            "DayByDay: your text is now with: Dentist - Tue, Dec 29, 3:00 pm.",
            (await ana.Last(Ana)).Text
        );

        // Without titles on the phone the answer names none.
        await ana.Choose(settings => settings with { Previews = false });
        Decides(app, "event", title: "Secret party", date: "2027-01-08", start: "20:00");
        await ana.Says("secret party january 8, 8 pm");
        Assert.Equal("DayByDay: added: an event on Fri, Jan 8, 8:00 pm.", (await ana.Last(Ana)).Text);

        // The user hears when nothing came of it, and sees why.
        Decides(app, "none");
        await ana.Says("what do I have today?");
        Assert.Equal(Nothing, (await ana.Last(Ana)).Text);
        text = await Text(ana, notes.Id);
        Assert.Equal(("nothing_to_add", true, null), (text.Reason, text.NeedsReview, text.Effect));
        // A word with one meaning is no note.
        var asked = app.OpenAi.Prompts.Count;
        await ana.Says("DONE");
        Assert.Equal("nothing_waits", (await ana.Reviews())[0].Reason);
        Assert.Equal(asked, app.OpenAi.Prompts.Count);
    }

    // An answer to somebody who waits, or to a reminder, comes first. Only what answers nothing is a note, so no note ever
    // goes to a person.
    [PlanningFact]
    public async Task ANoteNeverReachesAPersonWhoWaitsForAnAnswer()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        await ana.Hears(Somebody, "Hello?");
        var free = await Only(ana);
        await ana.Answer(free.Id, "Who is this?");
        await app.Settle();
        // Only a linked conversation can reach the user's phone after sorting. It stays answerable if unlinked later.
        var repair = await ana.Todo("Repair the car", null);
        await ana.Link(free.Id, Todo, repair);
        Decides(app, "none");
        await ana.Hears(Somebody, "Sam from the garage. When do you come?");
        await app.Settle();
        await ana.Link(free.Id, Todo, repair, linked: false);
        var letters = (await ana.Letters()).Count(letter => letter.To == Somebody);

        app.OpenAi.Outputs.Enqueue("""{"action":"none","entry":null,"minutes":null,"words":null}""");
        Decides(app, "task", title: "Buy milk");
        await ana.Says("buy milk");
        Assert.Equal("DayByDay: added: Buy milk.", (await ana.Last(Ana)).Text);
        Assert.Equal(letters, (await ana.Letters()).Count(letter => letter.To == Somebody));
        // The one that asks what the text answers knows the conversation, although it is about no task or event.
        Assert.Contains(
            "1. Conversation with \"somebody without a name\". Last sent: ",
            app.OpenAi.Prompts[^2].Input
        );
        app.OpenAi.Outputs.Enqueue("""{"action":"answer","entry":1,"minutes":null,"words":"at five"}""");
        await ana.Says("at five");
        Assert.Equal("Ana Sample: at five", (await ana.Last(Somebody)).Text);

        // Without reading replies a note could go to a person who waits, so sorting waits as well. The choice stays saved.
        await ana.Allow(settings => settings with { Replies = false });
        var sorting = (await ana.Ai("sms")).Of("sorting");
        Assert.Equal(("on", "blocked", "needs_replies"), (sorting.Value, sorting.State, sorting.Reason));
        await ana.Allow(settings => settings with { Replies = true });
        // Without replies that do something a text of the user does nothing, also with OpenAI.
        await ana.Choose(settings => settings with { Commands = false });
        var asked = app.OpenAi.Prompts.Count;
        await ana.Says("buy bread");
        Assert.Equal("commands_off", (await ana.Reviews())[0].Reason);
        Assert.Equal(asked, app.OpenAi.Prompts.Count);
    }

    [PlanningFact]
    public async Task AnUnlinkedReplyWaitsForSortingBeforeItCanReachThePhone()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        Decides(app, "none");
        await ana.Hears(Somebody, "Hello?");
        var thread = await Only(ana);
        await ana.Answer(thread.Id, "Who is this?");
        await app.Settle();
        Decides(app, "none");
        await ana.Hears(Somebody, "Sam from the garage.");
        await app.Settle();
        Assert.DoesNotContain(await ana.Letters(), letter => letter.To == Ana);
        Assert.Equal(0, (await ana.Messages()).Waiting);
        Decides(app, "task", title: "Pick up the car");
        await ana.Hears(Somebody, "Please pick up the car tomorrow.");
        await app.Settle();
        Assert.Contains(
            "pick up the car tomorrow",
            Assert.Single(await ana.Letters(), letter => letter.To == Ana).Text
        );
        Assert.Single((await ana.Threads(new(LinkedOnly: true))).Items);
    }

    // ---- when nothing comes of it ----

    [PlanningFact]
    public async Task WithoutTheChoiceOrAnAnswerOfOpenAiATextIsOnlyShown()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Hears(Somebody, "Your parcel arrives tomorrow");
        await ana.Reads();
        await ana.Hears(Somebody, "Between 9 and 11");
        Assert.Empty(app.OpenAi.Prompts);
        var free = await Only(ana);
        Assert.Equal((2, 0), (free.Unread, free.Links.Length));

        await ana.Sorts();
        app.OpenAi.Failure = new ApiErrorException("openai_unavailable", 502);
        await ana.Hears(Somebody, "Sorry, between 2 and 4");
        await ana.Says("buy milk");
        app.OpenAi.Failure = null;
        foreach (var answer in new[] { "no JSON", """{"decision":"delete"}""" })
        {
            app.OpenAi.Outputs.Enqueue(answer);
            await ana.Hears(Somebody, "Are you home?");
        }
        // An entry that was not in the list and a title that is missing mean nothing.
        Decides(app, "link", entry: 7);
        await ana.Hears(Somebody, "Hello?");
        Decides(app, "task");
        await ana.Hears(Somebody, "Hello again?");
        // Decided for a day that cannot be right.
        Decides(app, "event", title: "Party", date: "2019-01-08");
        await ana.Hears(Somebody, "Remember the party of 2019?");
        var threads = (await ana.Threads(new(Kind: ConversationEntry.Guest))).Items;
        Assert.All((await ana.Thread(Assert.Single(threads).Id)).Messages, message =>
        {
            Assert.Null(message.Effect);
            Assert.Null(message.Reason);
            Assert.False(message.NeedsReview);
        });
        // The user's own words wait with the reason, because the user expects something of them.
        var notes = Assert.Single((await ana.Threads(new(Kind: ConversationEntry.Personal))).Items);
        Assert.Equal(
            ("openai_unavailable", true),
            ((await Text(ana, notes.Id)).Reason, (await Text(ana, notes.Id)).NeedsReview)
        );
        Assert.StartsWith(Nothing, (await ana.Last(Ana)).Text);
        // One request for each text, also after a failure.
        var asked = app.OpenAi.Prompts.Count;
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Equal(7, asked);
        Assert.Equal((asked, 0), (app.OpenAi.Prompts.Count, (await ana.Todos()).Length));
    }

    [PlanningFact]
    public async Task NobodyFillsThePlannerOrRunsUpTheCost()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        Decides(app, "none");
        await ana.Hears(Somebody, "One");
        await Count("sorting_sender", 20);
        Decides(app, "task", title: "Never");
        await ana.Hears(Somebody, "Two");
        Assert.Single(app.OpenAi.Prompts);
        // Another sender still counts, and so does the user.
        app.OpenAi.Outputs.Clear();
        Decides(app, "task", title: "Call back");
        await ana.Hears("+15145550128", "Please call me back");
        Assert.Single(await ana.Todos());
        await Count("sorting", 200);
        await ana.Hears("+15145550127", "Please call me too");
        await ana.Says("buy milk");
        Assert.Equal(2, app.OpenAi.Prompts.Count);
        Assert.Equal(["reading_limit"], await ana.Reasons());
        // Every text is there to be read.
        Assert.Equal(4, (await ana.Threads()).Total);

        async Task Count(string kind, int count)
        {
            await using var db = app.Db();
            await db
                .Counters.Where(row => row.Kind == kind)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Count, count));
        }
    }

    // What waits for the user is as private as the text, and a new key of the user changes nothing for them.
    [PlanningFact]
    public async Task ASuggestionIsEncryptedAndSurvivesANewKey()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await Sorter(app, Ana);
        var visit = await ana.Event("Dentist", Tomorrow);
        Decides(app, "change", entry: 1, notes: "Bring the hippopotamus papers");
        await ana.Hears(Somebody, "Bring your papers");
        var before = await Sealed();
        Assert.DoesNotContain("hippopotamus", before);
        await app.As<IEncryptionService, bool>(ana.Id, service => service.ChangeKey(default));
        Assert.NotEqual(before, await Sealed());
        var text = await Text(ana, (await Only(ana)).Id);
        Assert.Equal("Bring the hippopotamus papers", text.Effect!.Change!.Note);
        Assert.True(await Decide(ana, text, true));
        Assert.Equal("Bring the hippopotamus papers", (await ana.Event(visit)).Description);
        await using var db = app.Db(ana.Id);
        Assert.False(await db.Messages.AnyAsync(row => row.Proposal != null));

        async Task<string> Sealed()
        {
            await using var rows = app.Db(ana.Id);
            return await rows
                .Messages.Where(row => row.Proposal != null)
                .Select(row => row.Proposal!)
                .SingleAsync();
        }
    }
}
