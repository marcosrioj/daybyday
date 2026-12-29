using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Sms;

// One conversation about several tasks and events. It began with one of them: the time that the person was told and their
// confirmation are about that one. The user links the others to it, and may go on writing from each of them.
[Collection("planning")]
public sealed class SmsLinkTests(PlanningDatabase database)
{
    private const string Ana = "+14165550110";
    private const string Ben = "+14165550111";
    private const string Sam = "+15145550120";
    private const string Lee = "+15145550121";
    private const string Todo = ConversationEntry.Task;
    private const string Event = ConversationEntry.Event;

    private static readonly DateTimeOffset Tomorrow = SmsHarness.Morning.AddHours(28);

    [PlanningFact]
    public async Task EveryLinkedTaskAndEventLeadsToTheConversationAndNothingIsSent()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var walk = await ana.Event("Walk", Tomorrow.AddHours(3));
        var cheese = await ana.Todo("Buy cheese", new(2026, 12, 30));
        var other = await ana.Todo("Call the bank", due: null);
        var thread = (await ana.Invite(lunch, sam)).ThreadId;
        await app.Settle();
        var shown = await ana.Do(service => service.Preview(new(ThreadId: thread, Text: "See you"), default));
        var letters = await ana.Letters();

        Assert.True(await ana.Link(thread, Todo, cheese));
        Assert.True(await ana.Link(thread, Event, walk));
        // The same link again, and the event that the conversation is about anyway.
        Assert.True(await ana.Link(thread, Event, walk));
        Assert.True(await ana.Link(thread, Event, lunch));

        foreach (var (kind, id) in new[] { (Event, lunch), (Event, walk), (Todo, cheese) })
        {
            var found = Assert.Single((await ana.Threads(new(ItemKind: kind, ItemId: id))).Items);
            Assert.Equal(
                (thread, Event, lunch, "Lunch", false, Tomorrow),
                (found.Id, found.ItemKind, found.ItemId, found.Title, found.ItemRemoved, found.StartUtc)
            );
            Assert.Equal<SmsLinkDto>(
                [
                    new(Todo, cheese, "Buy cheese", null, new(2026, 12, 30)),
                    new(Event, walk, "Walk", Tomorrow.AddHours(3), null),
                ],
                found.Links
            );
        }
        Assert.Empty((await ana.Threads(new(ItemKind: Todo, ItemId: other))).Items);
        Assert.Equal(2, (await ana.Thread(thread)).Thread.Links.Length);
        // The activity of each record tells it once.
        var list = (await ana.Todo(cheese)).ListId;
        Assert.Equal(
            [$"primary event={walk}", $"list={list} task={cheese}"],
            (await Entries()).Select(item => item.Target)
        );
        var linked = (await Entries())[0].Id;
        var entry = await app.As<IActivityService, ActivityPageDto>(ana.Id, service =>
            service.List(0, 1, null, null, null, linked, default, includeChanges: true)
        );
        var change = Assert.Single(Assert.Single(entry.Items).Changes!);
        Assert.Equal(
            ("Text conversation", "Not linked", "Linked"),
            (change.Field, change.Before, change.After)
        );

        // No message went out, and what the user agreed to before is still what goes out.
        Assert.Equal(letters, await ana.Letters());
        await ana.Do(service => service.Reply(thread, new("See you", shown.Approval), default));
        Assert.Equal("Ana Sample: See you", (await ana.Last(Sam)).Text);

        Assert.True(await ana.Link(thread, Todo, cheese, false));
        Assert.True(await ana.Link(thread, Todo, cheese, false));
        Assert.Empty((await ana.Threads(new(ItemKind: Todo, ItemId: cheese))).Items);
        Assert.Equal([walk], (await ana.Thread(thread)).Thread.Links.Select(link => link.ItemId));
        Assert.Equal(3, (await Entries()).Length);
        await SmsHarness.Refused("sms_first_item", 409, () => ana.Link(thread, Event, lunch, false));

        async Task<ActivityDto[]> Entries() =>
            [.. (await app.Activity(ana.Id)).Items.Where(item => item.Action == "sms_link")];
    }

    [PlanningFact]
    public async Task TheIdOfItsSourceNamesARecordToo()
    {
        const string source = "message-1@example.invalid";
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var thread = (await ana.Invite(await ana.Event("Lunch", Tomorrow), sam)).ThreadId;
        var task = await app.As<ITasksService, string>(ana.Id, service =>
            service.Create(
                new("@default", "Bring cheese", "", null, false, Provider: "google", ExternalId: source),
                default
            )
        );

        Assert.True(await ana.Link(thread, Todo, source));
        Assert.True(await ana.Link(thread, Todo, task));
        Assert.Equal([task], (await ana.Thread(thread)).Thread.Links.Select(link => link.ItemId));
        foreach (var name in new[] { source, task, Guid.Parse(task).ToString("D").ToUpperInvariant() })
        {
            var found = Assert.Single((await ana.Threads(new(ItemKind: Todo, ItemId: name))).Items);
            Assert.Equal(thread, found.Id);
        }
        Assert.True(await ana.Link(thread, Todo, source, false));
        Assert.Empty((await ana.Threads(new(ItemKind: Todo, ItemId: source))).Items);
    }

    [PlanningFact]
    public async Task OnlyAConversationWithAPersonIsLinkedAndOnlyToRecordsOfItsUser()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var ben = await app.Owner(Ben);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var thread = (await ana.Invite(lunch, sam)).ThreadId;
        var his = await ben.Event("Training", Tomorrow);
        await SmsHarness.Refused("sms_conversation_missing", 404, () => ben.Link(thread, Event, his));
        await SmsHarness.Refused("sms_conversation_missing", 404, () => ben.Link(thread, Event, his, false));
        await SmsHarness.Refused("sms_item_missing", 404, () => ana.Link(thread, Event, his));
        await SmsHarness.Refused("sms_item_missing", 404, () => ana.Link(thread, Todo, "no-such-task"));
        await SmsHarness.Refused("sms_item_missing", 404, () => ana.Link(thread, "question", lunch));
        await SmsHarness.Refused("sms_conversation_missing", 404, () =>
            ana.Link(Guid.NewGuid(), Event, lunch)
        );
        Assert.Empty((await ben.Threads()).Items);

        // The reminders on the user's own phone are about their task and nothing else.
        var chore = await ana.Todo("Pay the rent", new(2026, 12, 29));
        await ana.Remind(Todo, chore);
        await app.Pass(TimeSpan.FromHours(23));
        var own = Assert.Single((await ana.Threads(new(Kind: ConversationEntry.Personal))).Items);
        Assert.Equal((Todo, chore, 0), (own.ItemKind, own.ItemId, own.Links.Length));
        await SmsHarness.Refused("sms_own_conversation", 409, () => ana.Link(own.Id, Event, lunch));
        Assert.Equal(thread, Assert.Single((await ana.Threads(new(Kind: ConversationEntry.Guest))).Items).Id);

        // A repeating event is one of its dates.
        var series = await ana.Event("Class", Tomorrow, recurrence: "weekly");
        await SmsHarness.Refused("sms_occurrence_required", 409, () => ana.Link(thread, Event, series));
        var second = (await Dates(app, ana, new(2026, 12, 29), 14)).Where(item => item.Recurring).ToArray()[
            1
        ];
        Assert.True(await ana.Link(thread, Event, second.Id));
        var link = Assert.Single((await ana.Thread(thread)).Thread.Links);
        Assert.Equal((second.Id, "Class", Tomorrow.AddDays(7)), (link.ItemId, link.Title, link.StartUtc));

        var last = "";
        for (var count = 1; count < SmsLimits.MaxLinks; count++)
        {
            last = await ana.Todo($"Task {count}", due: null);
            await ana.Link(thread, Todo, last);
        }
        var extra = await ana.Todo("One too many", due: null);
        await SmsHarness.Refused("sms_link_limit", 409, () => ana.Link(thread, Todo, extra));
        // One that is linked already needs no more room, and taking one away makes some.
        Assert.True(await ana.Link(thread, Todo, last));
        await ana.Link(thread, Todo, last, false);
        Assert.True(await ana.Link(thread, Todo, extra));
        Assert.Equal(SmsLimits.MaxLinks, (await ana.Thread(thread)).Thread.Links.Length);
    }

    [PlanningFact]
    public async Task AConversationShowsItsRecordsAsTheyAreNow()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var walk = await ana.Event("Walk", Tomorrow.AddHours(3));
        var thread = (await ana.Invite(lunch, sam)).ThreadId;
        await ana.Link(thread, Event, walk);

        await ana.Change(lunch, item => item with { Title = "Picnic" });
        await ana.Change(walk, item => item with { Title = "Long hike" });
        Assert.Equal(("Picnic", "Long hike"), await Titles());
        // The person still speaks of the lunch, so both names find it.
        foreach (var words in new[] { "picnic", "lunch", "long hike" })
        {
            Assert.Equal(1, (await ana.Threads(new(Search: words))).Total);
        }
        Assert.Equal(0, (await ana.Threads(new(Search: "walk"))).Total);

        await ana.DeleteEvent(walk);
        Assert.Equal(("Picnic", null), await Titles());
        Assert.Equal(0, (await ana.Threads(new(Search: "long hike"))).Total);
        // A link to something that is gone can be taken away, and else it is back when the user undoes the deletion.
        await Undo(app, ana, Event, walk);
        Assert.Equal(("Picnic", "Long hike"), await Titles());
        await ana.DeleteEvent(walk);
        Assert.True(await ana.Link(thread, Event, walk, false));
        await Undo(app, ana, Event, walk);
        Assert.Equal(("Picnic", null), await Titles());

        // An event that moves shows its new time at once. What the person was told is shown only when it is gone.
        var later = Tomorrow.AddDays(2);
        await ana.Change(lunch, item => item with { StartUtc = later, EndUtc = later.AddHours(1) });
        Assert.Equal(later, (await ana.Thread(thread)).Thread.StartUtc);
        await ana.DeleteEvent(lunch);
        var left = (await ana.Thread(thread)).Thread;
        Assert.Equal(("Lunch", true, Tomorrow), (left.Title, left.ItemRemoved, left.StartUtc));
        await Undo(app, ana, Event, lunch);
        Assert.Equal(("Picnic", null), await Titles());

        async Task<(string?, string?)> Titles()
        {
            var item = Assert.Single((await ana.Threads()).Items);
            Assert.False(item.ItemRemoved);
            return (item.Title, item.Links.SingleOrDefault()?.Title);
        }
    }

    [PlanningFact]
    public async Task AMessageFromALinkedRecordGoesOnInTheConversation()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lee = await ana.Friend("Lee Guest", Lee);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var cheese = await ana.Todo("Buy cheese", new(2026, 12, 29));
        var thread = (await ana.Invite(lunch, sam)).ThreadId;
        await app.Settle();
        await ana.Link(thread, Todo, cheese);

        var shown = await ana.Do(service =>
            service.Preview(new(Todo, cheese, sam, Text: "Brie or cheddar?"), default)
        );
        var draft = await Write(ana, Todo, cheese, sam, "Brie or cheddar?");
        // The person knows who writes and how to stop, so the words stand alone.
        Assert.Equal("Ana Sample: Brie or cheddar?", draft.Preview.Text);
        Assert.Equal((thread, draft.Preview.Text), (draft.ThreadId, shown.Text));
        var sent = await ana.Do(service => service.SendDraft(draft.Id, new(draft.Preview.Approval), default));
        Assert.Equal(thread, sent.ThreadId);
        await app.Settle();
        Assert.Equal(SmsStates.Delivered, (await ana.Last(Sam)).State);
        Assert.Equal(1, (await ana.Threads(new(ParticipantId: sam))).Total);

        // The conversation is with Sam. Somebody else gets one of their own, about the task.
        var hers = await Write(ana, Todo, cheese, lee, "Do you eat cheese?");
        Assert.NotEqual(thread, hers.ThreadId);
        var about = (await ana.Thread(hers.ThreadId)).Thread;
        Assert.Equal(("Buy cheese", new DateOnly(2026, 12, 29)), (about.Title, about.Date));
        Assert.Equal(2, (await ana.Threads(new(ItemKind: Todo, ItemId: cheese))).Total);

        // The user closed it, so the next message starts another one, about the task.
        await ana.Do(service => service.ChangeThread(thread, new(Closed: true), default));
        var next = await Write(ana, Todo, cheese, sam, "Never mind the cheese");
        Assert.NotEqual(thread, next.ThreadId);
        Assert.Equal((Todo, cheese), await Began(ana, next.ThreadId));
    }

    [PlanningFact]
    public async Task AFirstMessageIsAboutTheRecordFromWhichItIsWritten()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var walk = await ana.Event("Walk", Tomorrow.AddHours(3));
        var talk = await ana.Event("Talk", Tomorrow.AddHours(6));

        // Nobody was told about the lunch yet, so an invitation to the walk cannot go on there.
        var first = await Write(ana, Event, lunch, sam, "");
        await ana.Link(first.ThreadId, Event, walk);
        var second = await Write(ana, Event, walk, sam, "");
        Assert.NotEqual(first.ThreadId, second.ThreadId);
        Assert.Contains("Tue, Dec 29, 5:00 pm", second.Preview.Text);
        Assert.Null((await ana.Thread(first.ThreadId)).Thread.IntroducedUtc);
        await Send(first);
        await app.Settle();
        Assert.NotNull((await ana.Thread(first.ThreadId)).Thread.IntroducedUtc);
        await Send(second);
        await app.Settle();
        // Now both go on. The walk has a conversation of its own and keeps it.
        Assert.Equal(second.ThreadId, (await Write(ana, Event, walk, sam, "Bring boots")).ThreadId);

        // A record that two of them are linked to goes on in the one that changed last.
        await ana.Link(first.ThreadId, Event, talk);
        await ana.Link(second.ThreadId, Event, talk);
        await ana.Answer(first.ThreadId, "See you there");
        Assert.Equal(first.ThreadId, (await Write(ana, Event, talk, sam, "Hello")).ThreadId);
        await ana.Answer(second.ThreadId, "And there");
        Assert.Equal(second.ThreadId, (await Write(ana, Event, talk, sam, "Hello")).ThreadId);

        // The first message to a phone says how to stop, so the text of the other draft is shorter by then.
        async Task Send(SmsDraftResultDto draft)
        {
            var saved = await ana.Do(service => service.Draft(draft.Id, default));
            await ana.Do(service => service.SendDraft(draft.Id, new(saved.Preview.Approval), default));
        }
    }

    [PlanningFact]
    public async Task AConfirmationIsAboutTheFirstAppointmentOnly()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var walk = await ana.Event("Walk", Tomorrow.AddHours(3));
        var thread = (await ana.Invite(lunch, sam)).ThreadId;
        await app.Settle();
        await ana.Link(thread, Event, walk);
        await ana.Says("CONFIRM", sam);
        Assert.NotNull((await ana.Thread(thread)).Thread.ConfirmedUtc);
        Assert.StartsWith("DayByDay: Sam Guest confirmed Tue, Dec 29, 2:00 pm.", (await ana.Last(Ana)).Text);

        // The walk moves, and nobody had confirmed the walk.
        await ana.Change(walk, item =>
            item with
            {
                StartUtc = Tomorrow.AddHours(4),
                EndUtc = Tomorrow.AddHours(5),
            }
        );
        await ana.Answer(thread, "Good");
        Assert.NotNull((await ana.Thread(thread)).Thread.ConfirmedUtc);
        await app.Settle();
        Assert.Equal(SmsStates.Delivered, (await ana.Last(Sam)).State);
        // The lunch goes, and a word about it confirms nothing else.
        await ana.Change(lunch, item =>
            item with
            {
                StartUtc = Tomorrow.AddHours(1),
                EndUtc = Tomorrow.AddHours(2),
            }
        );
        await ana.Answer(thread, "It is at 3 now");
        await app.Settle();
        await ana.DeleteEvent(lunch);
        await ana.Says("CONFIRM", sam);
        var left = await ana.Thread(thread);
        Assert.Null(left.Thread.ConfirmedUtc);
        Assert.True(left.Thread.NeedsReview);
    }

    [PlanningFact]
    public async Task AConversationGoesOnAboutALinkedRecordAfterTheFirstIsDeleted()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lee = await ana.Friend("Lee Guest", Lee);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var coffee = await ana.Event("Coffee", Tomorrow.AddHours(1));
        var walk = await ana.Event("Walk", Tomorrow.AddHours(3));
        var cheese = await ana.Todo("Buy cheese", new(2026, 12, 29));
        var linked = (await ana.Invite(lunch, sam)).ThreadId;
        var alone = (await ana.Invite(coffee, lee)).ThreadId;
        await app.Settle();
        await ana.Link(linked, Event, walk);
        await ana.Link(linked, Todo, cheese);
        // One draft waits for its approval, and one message is approved and waits to go out.
        var draft = await Write(ana, Event, lunch, sam, "Here is the menu");
        app.Settings[Variables.SmsStop] = "1";
        await ana.Answer(linked, "The lunch is at noon");
        await ana.DeleteEvent(lunch);
        await ana.DeleteEvent(coffee);
        app.Settings[Variables.SmsStop] = "0";
        await app.Settle();
        // What was approved about the lunch is not sent after it is gone.
        var dropped = await ana.Last(Sam);
        Assert.Equal(
            ("Ana Sample: The lunch is at noon", SmsStates.Cancelled),
            (dropped.Text, dropped.State)
        );

        Assert.Null((await ana.Thread(linked)).Problem);
        Assert.Equal("item_removed", (await ana.Thread(alone)).Problem);
        // The page, a draft, the phone of the user and a question of the person: each of them goes on.
        await ana.Answer(linked, "We walk instead");
        await app.Settle();
        Assert.Equal(SmsStates.Delivered, await State("Ana Sample: We walk instead"));
        var saved = await ana.Do(service => service.Draft(draft.Id, default));
        await ana.Do(service => service.SendDraft(draft.Id, new(saved.Preview.Approval), default));
        await app.Settle();
        Assert.Equal(SmsStates.Delivered, await State("Ana Sample: Here is the menu"));
        await ana.Says("How far is it?", sam);
        Assert.Contains("How far is it?", (await ana.Last(Ana)).Text);
        await ana.Says("Five kilometres");
        await app.Settle();
        Assert.Equal(SmsStates.Delivered, await State("Ana Sample: Five kilometres"));
        Assert.Empty(await ana.Reviews());
        Assert.Equal(1, (await ana.Threads(new(ParticipantId: sam))).Total);

        // When nothing is left of it, nobody can write in it any more.
        await ana.DeleteEvent(walk);
        Assert.Null((await ana.Thread(linked)).Problem);
        await ana.Link(linked, Todo, cheese, false);
        Assert.Equal("item_removed", (await ana.Thread(linked)).Problem);
        await SmsHarness.Refused("sms_item_missing", 404, () => ana.Answer(linked, "Hello?"));
        await SmsHarness.Refused("sms_item_missing", 404, () => ana.Answer(alone, "Hello?"));

        async Task<string> State(string text) =>
            (await ana.Letters()).Single(letter => letter.To == Sam && letter.Text == text).State;
    }

    [PlanningFact]
    public async Task AConversationLastsUntilAfterItsLastLinkedAppointment()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lee = await ana.Friend("Lee Guest", Lee);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var party = await ana.Event("Party", Tomorrow.AddDays(50));
        var someday = await ana.Todo("Some day", DateOnly.MaxValue);
        var linked = (await ana.Invite(lunch, sam)).ThreadId;
        var alone = (await ana.Invite(lunch, lee)).ThreadId;
        await app.Settle();
        await ana.Link(linked, Event, party);
        // The time after the party counts from its end.
        Assert.Equal(Tomorrow.AddDays(80).AddHours(1), (await ana.Thread(linked)).ExpiresUtc);
        Assert.True((await ana.Thread(alone)).ExpiresUtc < Tomorrow.AddDays(31));

        await app.Pass(TimeSpan.FromDays(40));
        Assert.Equal("closed", (await ana.Thread(alone)).Problem);
        await ana.Says("What shall I bring?", sam);
        Assert.Equal("What shall I bring?", (await ana.Thread(linked)).Thread.LastText);
        // An answer keeps the time after the party too.
        await ana.Answer(linked, "A cake");
        Assert.Equal(Tomorrow.AddDays(80).AddHours(1), (await ana.Thread(linked)).ExpiresUtc);

        // A link never opens a conversation whose time is over, and it is still worth having.
        Assert.True(await ana.Link(alone, Event, party));
        Assert.Equal("closed", (await ana.Thread(alone)).Problem);
        Assert.Equal(2, (await ana.Threads(new(ItemKind: Event, ItemId: party))).Total);
        // The last date of the calendar is a date like another.
        Assert.True(await ana.Link(linked, Todo, someday));
        await app.Pass(TimeSpan.FromDays(100));
        Assert.Null((await ana.Thread(linked)).Problem);
        await ana.Answer(linked, "It was a great party");
    }

    [PlanningFact]
    public async Task ALinkGoesWithItsConversationAndSurvivesANewKey()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var lee = await ana.Friend("Lee Guest", Lee);
        var walk = await ana.Event("Walk", Tomorrow.AddHours(3));
        var thread = (await ana.Invite(await ana.Event("Lunch", Tomorrow), sam)).ThreadId;
        var draft = await Write(ana, Event, await ana.Event("Coffee", Tomorrow), lee, "Hello");
        await ana.Link(thread, Event, walk);
        await ana.Link(draft.ThreadId, Event, walk);
        await using var db = app.Db(ana.Id);
        Assert.Equal(2, await db.Links.CountAsync());

        // The conversation of a draft that is deleted leaves nothing.
        await ana.Do(service => service.DeleteDraft(draft.Id, default));
        Assert.Equal(thread, (await db.Links.SingleAsync()).ConversationId);
        await app.As<IEncryptionService, bool>(ana.Id, service => service.ChangeKey(default));
        Assert.Equal("Walk", Assert.Single((await ana.Thread(thread)).Thread.Links).Title);
        // Nobody else has a row of it, and an old conversation goes with its links.
        await using (var other = app.Db(Guid.NewGuid()))
        {
            Assert.Empty(await other.Links.ToArrayAsync());
        }
        await app.Pass(TimeSpan.FromDays(400));
        Assert.Empty((await ana.Threads()).Items);
        Assert.Empty(await db.Links.ToArrayAsync());
    }

    // ---- helpers ----

    private static Task<SmsDraftResultDto> Write(
        SmsOwner owner,
        string kind,
        string item,
        Guid person,
        string text
    ) => owner.Do(service => service.CreateDraft(new(kind, item, text, person), default));

    private static async Task<(string?, string?)> Began(SmsOwner owner, Guid thread)
    {
        var item = (await owner.Thread(thread)).Thread;
        return (item.ItemKind, item.ItemId);
    }

    private static async Task<CalendarEventDto[]> Dates(
        SmsHarness app,
        SmsOwner owner,
        DateOnly from,
        int days
    ) =>
        (
            await app.As<ICalendarService, CalendarPageDto>(owner.Id, service =>
                service.List(from, from.AddDays(days), SmsHarness.Zone, default)
            )
        ).Events;

    private static Task<UndoResultDto> Undo(SmsHarness app, SmsOwner owner, string kind, string id) =>
        app.As<IRecordHistoryService, UndoResultDto>(owner.Id, service =>
            service.Undo(kind, id, null, default)
        );
}
