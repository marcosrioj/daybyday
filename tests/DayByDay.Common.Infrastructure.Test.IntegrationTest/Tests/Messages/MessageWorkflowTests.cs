using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Settings;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// What a message means and what it may do is the same for every channel and every provider. Each scenario runs with text
// messages, with Gmail, and with another mail service that DayByDay was never made for. OpenAI is a fake that says what the
// test tells it to say, so these tests are about what it is asked, what is accepted as an answer and what comes of it.
[Collection("planning")]
public sealed class MessageWorkflowTests(PlanningDatabase database)
{
    private const string Todo = ConversationEntry.Task;
    private const string Event = ConversationEntry.Event;
    private const string Code = "482913";

    public static readonly TheoryData<string> Ways = new(
        MessageRoute.Sms,
        MessageRoute.Gmail,
        MessageRoute.OtherMail
    );

    // Tuesday at two in the afternoon in Toronto.
    private static readonly DateTimeOffset Tomorrow = MessageHarness.Morning.AddHours(28);

    private static (string Status, string Actor, string? Reason) Of(MessageOutcomeDto step) =>
        (step.Status, step.Actor, step.Reason);

    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task UnlinkedArrivalsStayQuietAndExpireAfterSorting(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        await ana.Sorts(way.Channel, PreferenceEntry.Review);
        await ana.Allow(settings => settings with { Notices = true }, way.Channel);
        way.Decides("task", title: "Send the form", date: "2027-01-04");
        await way.Hears("Clinic", "Please send us the form by January 4.");
        Assert.Equal(MessageResults.Offered, (await way.Step(MessageStages.Sorting)).Status);
        Assert.Empty(await ana.Bell());
        Assert.Equal(0, (await ana.Messages()).Waiting);
        Assert.Empty((await ana.Threads(new(LinkedOnly: true))).Items);
        await app.Pass(TimeSpan.FromDays(6));
        var thread = Assert.Single((await ana.Threads()).Items);
        Assert.True(thread.NeedsReview);
        await app.Pass(TimeSpan.FromDays(1));
        Assert.Empty((await ana.Threads()).Items);
        Assert.Empty(await ana.Bell());
        if (way is EmailRoute email)
        {
            Assert.Single(email.Mailbox.Mails);
        }
    }

    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task AManualLinkProtectsTheArrivalAndFiltersBeforeSearchAndPaging(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        await ana.Sorts(way.Channel);
        way.Decides();
        await way.Hears("Clinic", "Please keep this receipt.");
        var first = (await way.Last()).ThreadId!.Value;
        way.Decides();
        await way.Hears("Shop", "Here is your receipt.");
        Assert.Equal(2, (await ana.Threads(new(Search: "receipt"))).Total);
        await app.Pass(TimeSpan.FromDays(6));
        var visit = await ana.Event("Visit", app.Clock.Now.AddDays(3));
        await ana.Link(first, Event, visit);
        var page = await ana.Threads(new(Search: "receipt", Limit: 1, Unread: true, LinkedOnly: true));
        Assert.Equal((1, false, first), (page.Total, page.HasMore, Assert.Single(page.Items).Id));
        Assert.Equal(1, (await ana.Messages()).Waiting);
        await app.Pass(TimeSpan.FromDays(2));
        Assert.Equal(first, Assert.Single((await ana.Threads()).Items).Id);
        Assert.Single((await ana.Thread(first)).Messages);
    }

    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task RetentionIsPersonalAndAlsoAppliesToExistingArrivals(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        var ben = app.User();
        Assert.Equal(7, (await ana.Messages()).UnlinkedKeepDays);
        await ana.Sorts(way.Channel);
        way.Decides();
        await way.Hears("Shop", "Thanks for coming in.");
        await app.Pass(TimeSpan.FromDays(2));
        Assert.Single((await ana.Threads()).Items);
        await MessageHarness.Refused("invalid_message", 422, () => Change(0));
        var limit = (await ana.Messages()).KeepDays;
        await MessageHarness.Refused("invalid_message", 422, () => Change(limit + 1));
        Assert.True(await Change(3));
        await MessageHarness.Refused("revision_conflict", 409, () => Change(1));
        Assert.Equal(3, (await ana.Messages()).UnlinkedKeepDays);
        Assert.Equal(7, (await ben.Messages()).UnlinkedKeepDays);
        await app.Pass(TimeSpan.FromDays(1));
        Assert.Empty((await ana.Threads()).Items);

        Task<bool> Change(int days) =>
            app.As<IMessageSettingsService, bool>(ana.Id, service =>
                service.ChangeRetention(new(days, 7), default)
            );
    }

    // ---- the user answers in their own words ----

    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task OwnWordsRepeatAReminderOrCompleteItsTask(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        await ana.Reads(channel: way.Channel);
        var rent = await way.Chore("Pay the rent");
        Assert.Equal(1, await way.Reminders());

        way.Understands("snooze", "Pay the rent", minutes: 120);
        await way.Says("de novo em duas horas");
        Assert.Equal(
            (MessageResults.Snoozed, OutcomeEntry.Ai, null),
            Of(await way.Step(MessageStages.Reply))
        );
        Assert.False((await ana.Todo(rent)).Completed);
        await app.Pass(TimeSpan.FromMinutes(100));
        Assert.Equal(1, await way.Reminders());
        await app.Pass(TimeSpan.FromMinutes(20));
        Assert.Equal(2, await way.Reminders());

        way.Understands("done", "Pay the rent");
        await way.Says("já paguei, pode marcar");
        Assert.True((await ana.Todo(rent)).Completed);
        var said = await way.Last();
        Assert.Equal(
            (MessageEntry.Done, "OpenAI", MessageEntry.Owner, false),
            (said.Kind, said.Agent, said.Leg, said.NeedsReview)
        );
        var step = said.Outcomes.Single(step => step.Stage == MessageStages.Reply);
        Assert.Equal((MessageResults.Completed, Todo, rent), (step.Status, step.ItemKind, step.ItemId));
        Assert.Equal(2, app.OpenAi.Prompts.Count);
        Assert.All(app.OpenAi.Prompts, prompt =>
            Assert.Contains("1. Reminder about the task \"Pay the rent\", Mon, Dec 28.", prompt.Input)
        );

        // Nothing is left that a message could be about, so nobody is asked.
        await way.Says("obrigada");
        Assert.Equal("nothing_waits", await way.Reason(MessageStages.Reply));
        Assert.Equal(2, app.OpenAi.Prompts.Count);
    }

    // The word with one meaning needs nobody to understand it. It works without any choice about OpenAI.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task ACommandWorksWithoutOpenAi(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        var rent = await way.Chore("Pay the rent");
        await way.Says("snooze 30");
        Assert.Equal(
            (MessageResults.Snoozed, OutcomeEntry.Rule, null),
            Of(await way.Step(MessageStages.Reply))
        );
        await app.Pass(TimeSpan.FromMinutes(30));
        Assert.Equal(2, await way.Reminders());
        await way.Says("Done");
        Assert.True((await ana.Todo(rent)).Completed);
        Assert.Equal(
            (MessageResults.Completed, OutcomeEntry.Rule, null),
            Of(await way.Step(MessageStages.Reply))
        );
        Assert.Empty(app.OpenAi.Prompts);
    }

    // OpenAI only points. It writes no word that another person reads, and a doubt is a no.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task OnlyTheUsersOwnWordsReachAPerson(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        var lunch = await ana.Event("Lunch", app.Clock.Now.AddHours(4));
        var sam = await way.Writes("Sam", Event, lunch);
        await way.Answers(sam, "Sam", "Could we do 3 pm?");
        await ana.Reads(channel: way.Channel);
        await ana.Remind(Event, lunch, 240, channel: way.Channel);
        await app.Tick();
        Assert.Equal(1, await way.Reminders());
        var before = await way.Told("Sam");

        // What it made better, what it invented, and an answer to something that is no person.
        way.Understands("answer", "Conversation with \"Sam Guest\"", words: "3 pm would be wonderful");
        await way.Says("Tell Sam that 3 pm works");
        Assert.Equal(
            (MessageResults.Unclear, OutcomeEntry.Ai, "unclear"),
            Of(await way.Step(MessageStages.Reply))
        );
        way.Understands("answer", "Conversation with \"Sam Guest\"");
        await way.Says("Tell Sam that 3 pm works");
        way.Understands("answer", "Reminder about", words: "3 pm works");
        await way.Says("Tell Sam that 3 pm works");
        way.Understands("none");
        await way.Says("I have to think about it");
        Assert.Equal(
            (MessageResults.Unclear, OutcomeEntry.Ai, "unclear"),
            Of(await way.Step(MessageStages.Reply))
        );
        Assert.True((await way.Last()).NeedsReview);
        Assert.Equal(before, await way.Told("Sam"));

        // The code of the door is for Sam alone. OpenAI sees that there is one, and Sam gets it.
        way.Understands(
            "answer",
            "Conversation with \"Sam Guest\"",
            words: "3 pm works, the door code is [code]"
        );
        await way.Says("Tell Sam that 3 pm works, the door code is 4417");
        var told = await way.Told("Sam");
        Assert.Equal(before.Length + 1, told.Length);
        Assert.Contains("3 pm works, the door code is 4417", told[^1]);
        Assert.DoesNotContain("Tell Sam", told[^1]);
        Assert.Equal((MessageResults.Passed, OutcomeEntry.Ai, null), Of(await way.Step(MessageStages.Reply)));
        // Sam's question is answered, and Sam sees the user as the writer and nobody else.
        var answer = (await ana.Thread(sam)).Messages.Last(message =>
            message.Leg == MessageEntry.Participant
        );
        Assert.Equal((MessageEntry.Out, "Sam Guest"), (answer.Direction, answer.Participant));
        Assert.Equal(5, app.OpenAi.Prompts.Count);
        Assert.All(app.OpenAi.Prompts, prompt =>
        {
            Assert.Contains("Person: Could we do 3 pm?", prompt.Input);
            Assert.DoesNotContain("@", prompt.Input);
            Assert.DoesNotContain("555", prompt.Input);
            Assert.DoesNotContain("4417", prompt.Input);
        });
    }

    // ---- another person answers ----

    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task APersonConfirmsTheAppointmentThatTheyMean(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        var walk = await ana.Event("Walk", Tomorrow.AddHours(3));
        var first = await way.Writes("Sam", Event, await ana.Event("Lunch", Tomorrow));
        var second = await way.Writes("Sam", Event, walk);
        var other = await way.Writes("Lee", Event, await ana.Event("Secret dinner", Tomorrow.AddHours(6)));
        await ana.Reads(channel: way.Channel);

        way.Understands("confirm", "Lunch");
        await way.Answers(second, "Sam", "Sim, estarei no almoço");
        Assert.Equal(
            (MessageResults.Confirmed, OutcomeEntry.Ai, null),
            Of(await way.Step(MessageStages.Reply))
        );
        Assert.NotNull(await Confirmed(first));
        Assert.Null(await Confirmed(second));

        // A condition, a question and a doubt are messages, and nothing is confirmed by them.
        way.Understands("message", "Walk");
        await way.Answers(second, "Sam", "Only if it does not rain");
        Assert.Equal((MessageResults.Filed, OutcomeEntry.Ai, null), Of(await way.Step(MessageStages.Reply)));
        way.Understands("none");
        await way.Answers(second, "Sam", "Hm, ok");
        // Something that belongs to nobody but the user.
        way.Understands("done", "Walk");
        await way.Answers(second, "Sam", "done");
        // Another time than the one that Sam was told.
        await ana.Change(walk, item =>
            item with
            {
                StartUtc = Tomorrow.AddHours(4),
                EndUtc = Tomorrow.AddHours(5),
            }
        );
        way.Understands("confirm", "Walk");
        await way.Answers(second, "Sam", "See you there!");
        Assert.Null(await Confirmed(second));
        Assert.Null(await Confirmed(other));

        // Only what Sam has with the user is in the question, and neither an address nor a number.
        Assert.Equal(5, app.OpenAi.Prompts.Count);
        Assert.All(app.OpenAi.Prompts, prompt =>
        {
            Assert.Contains("about the event \"Lunch\"", prompt.Input);
            Assert.Contains("about the event \"Walk\"", prompt.Input);
            Assert.DoesNotContain("Secret", prompt.Input);
            Assert.DoesNotContain("Lee", prompt.Input);
            Assert.DoesNotContain("@", prompt.Input);
            Assert.DoesNotContain("555", prompt.Input);
        });
        // Every word of Sam is there to read.
        Assert.Equal(5, (await ana.Threads()).Items.Sum(thread => thread.Unread));

        async Task<DateTimeOffset?> Confirmed(Guid thread) => (await ana.Thread(thread)).Thread.ConfirmedUtc;
    }

    // Whoever reads a code can use it, so OpenAI gets none, neither now nor as an earlier message.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task ACodeNeverReachesOpenAi(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        var sam = await way.Writes("Sam", Event, await ana.Event("Lunch", Tomorrow));
        await ana.Sorts(way.Channel);
        // An email often says something else beside its code, so the rest of it is read. A text message is not.
        var reads = way.Channel == MessageChannels.Email;
        if (reads)
        {
            way.Understands("message", "Lunch");
            way.Decides();
        }
        await way.Answers(sam, "Sam", $"My verification code is {Code}, keep it for me");
        Assert.Equal(reads ? 2 : 0, app.OpenAi.Prompts.Count);
        Assert.Equal(reads ? null : "code", await way.Reason(MessageStages.Sorting));
        way.Understands("message", "Lunch");
        way.Decides();
        await way.Answers(sam, "Sam", "Did you get it?");
        Assert.Equal(reads ? 4 : 2, app.OpenAi.Prompts.Count);
        Assert.Contains((await ana.Thread(sam)).Messages, message => message.Text.Contains(Code));

        // The user can send a code as well, and it is an earlier message of the next answer.
        await way.Writes("Sam", Event, await ana.Event("Walk", Tomorrow), $"The code of the door is {Code}");
        way.Understands("message", "Walk");
        way.Decides();
        await way.Answers(sam, "Sam", "Which door?");
        // What they note for themselves is sorted, without the code in it.
        await way.Chore("Water the plants");
        way.Understands("none");
        way.Decides();
        await way.Says($"The code of the alarm is {Code}. Buy tape.");
        Assert.Contains("Buy tape.", app.OpenAi.Prompts[^1].Input);
        Assert.Equal(MessageResults.Ignored, (await way.Step(MessageStages.Sorting)).Status);
        Assert.All(app.OpenAi.Prompts, prompt => Assert.DoesNotContain(Code, prompt.Input));
    }

    // ---- what a message means for the planner ----

    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task AnAppointmentIsAddedOnceAndSaysWhereItCameFrom(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        await ana.Sorts(way.Channel);
        way.Decides(
            "event",
            title: "Dentist",
            notes: "Bring the insurance card.",
            date: "2027-01-08",
            start: "15:00",
            end: "15:45",
            location: "12 Main Street"
        );
        await way.Hears("Clinic", "Your appointment is on January 8 at 3 pm, 12 Main Street.");
        var visit = Assert.Single(await ana.Events("Dentist"));
        var start = new DateTimeOffset(2027, 1, 8, 20, 0, 0, TimeSpan.Zero);
        Assert.Equal(
            (start, start.AddMinutes(45), "12 Main Street"),
            (visit.StartUtc, visit.EndUtc, visit.Location)
        );
        Assert.StartsWith("Bring the insurance card.", visit.Description);

        var message = await way.Last();
        Assert.Equal(
            (MessageEntry.Created, Event, visit.Id, "Dentist"),
            (message.Effect!.Outcome, message.Effect.ItemKind, message.Effect.ItemId, message.Effect.Title)
        );
        var step = message.Outcomes.Single(step => step.Stage == MessageStages.Sorting);
        Assert.Equal((MessageResults.Created, OutcomeEntry.Ai, null), Of(step));
        Assert.Equal((Event, visit.Id), (step.ItemKind, step.ItemId));
        Assert.Equal(
            message.ThreadId,
            Assert.Single((await ana.Threads(new(ItemKind: Event, ItemId: visit.Id))).Items).Id
        );

        // An assistant that works through the same message finds the event that is there.
        var origin = message.Origin!;
        var same = await app.As<ICalendarService, string>(
            ana.Id,
            service =>
                service.Create(
                    new(
                        Guid.NewGuid().ToString("N"),
                        "Dental appointment",
                        "",
                        MessageHarness.Zone,
                        StartUtc: start,
                        EndUtc: start.AddHours(1),
                        Provider: origin.Provider,
                        ExternalId: origin.ExternalId
                    ),
                    default
                ),
            "assistant"
        );
        Assert.Equal(visit.Id, same);
        Assert.Empty(await ana.Events("Dental appointment"));

        // Time passes, and nobody asks again.
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Single(app.OpenAi.Prompts);
        Assert.Single(await ana.Events("Dentist"));
    }

    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task WhatThePlannerHasIsLinkedAndNotAddedAgain(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        await ana.Sorts(way.Channel);
        way.Decides("task", title: "Send Sam the signed lease", notes: "By 5 pm.", date: "2026-12-30");
        await way.Hears("Sam", "Please send me the signed lease by Wednesday 5 pm");
        var lease = Assert.Single(await ana.Todos());
        Assert.Equal(
            ("Send Sam the signed lease", new DateOnly(2026, 12, 30), false),
            (lease.Title, lease.DueDate, lease.Completed)
        );
        // OpenAI did not notice that the task exists.
        way.Decides("task", title: "Send Sam the lease", date: "2026-12-30");
        await way.Hears("Sam", "Do not forget the lease, please");
        Assert.Equal((MessageResults.Linked, "repeated"), Result(await way.Step(MessageStages.Sorting)));
        // It did, and another one is about something else.
        way.Decides("link", "Send Sam the signed lease");
        await way.Hears("Lee", "Did Sam get the lease?");
        Assert.Equal((MessageResults.Linked, null), Result(await way.Step(MessageStages.Sorting)));
        Assert.Equal((MessageEntry.Linked, lease.Id), Effect(await way.Last()));
        way.Decides();
        await way.Hears("Lee", "Thank you!");
        Assert.Equal((MessageResults.Ignored, null), Result(await way.Step(MessageStages.Sorting)));
        Assert.Null((await way.Last()).Effect);
        Assert.Single(await ana.Todos());
        Assert.Equal(4, app.OpenAi.Prompts.Count);

        static (string, string?) Result(MessageOutcomeDto step) => (step.Status, step.Reason);
        static (string, string?) Effect(MessageDto message) =>
            (message.Effect!.Outcome, message.Effect.ItemId);
    }

    // The user sees what is and what would be. Only their yes about exactly that changes the planner.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task AnAppointmentMovesOnlyAfterTheUserSaysYes(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        var visit = await ana.Event("Visit", Tomorrow);
        var sam = await way.Writes("Sam", Event, visit);
        await ana.Sorts(way.Channel);
        way.Understands("message", "Visit");
        way.Decides("change", "Visit", start: "15:00", notes: "Bring the plans");
        await way.Answers(sam, "Sam", "Could we move the visit to 3 p.m.? Bring the plans");

        var message = await way.Last();
        var thread = await ana.Thread(message.ThreadId!.Value);
        Assert.True(thread.Thread.NeedsReview);
        Assert.Equal(
            (MessageEntry.Suggested, visit, Tomorrow, Tomorrow.AddHours(1), "Sam Guest"),
            (
                message.Effect!.Outcome,
                message.Effect.ItemId,
                message.Effect.StartUtc,
                message.Effect.EndUtc,
                message.Participant
            )
        );
        var change = message.Effect.Change!;
        Assert.Equal(
            (Tomorrow.AddHours(1), Tomorrow.AddHours(2), "Bring the plans"),
            (change.StartUtc, change.EndUtc, change.Note)
        );
        Assert.Equal(Tomorrow, (await ana.Event(visit)).StartUtc);
        Assert.Equal(2, app.OpenAi.Prompts.Count);

        // The appointment got another place after the user saw it, so they look again.
        await ana.Change(visit, item => item with { Location = "Cafe Nord" });
        await MessageHarness.Refused("revision_conflict", 409, () => Decide(message, true));
        Assert.Equal(Tomorrow, (await ana.Event(visit)).StartUtc);
        message = await way.Last();
        Assert.True(await Decide(message, true));
        var moved = await ana.Event(visit);
        Assert.Equal(
            (Tomorrow.AddHours(1), Tomorrow.AddHours(2), "Bring the plans", "Cafe Nord"),
            (moved.StartUtc, moved.EndUtc, moved.Description, moved.Location)
        );
        message = await way.Last();
        Assert.Equal(
            (MessageEntry.Applied, null, false),
            (message.Effect!.Outcome, message.Effect.Change, message.NeedsReview)
        );
        Assert.Equal(
            (MessageResults.Applied, OutcomeEntry.User, null),
            Of(message.Outcomes.Single(step => step.Stage == MessageStages.Review))
        );
        await MessageHarness.Refused("message_suggestion_closed", 409, () => Decide(message, false));
        // Sam learns it from the user and from nobody else.
        Assert.Single(await way.Told("Sam"));

        // It stands in the history of the planner like everything else, and can be taken back.
        await ana.Undo();
        Assert.Equal(Tomorrow, (await ana.Event(visit)).StartUtc);
        Assert.Single(await ana.Events("Visit"));

        // One that they do not want changes nothing.
        way.Understands("message", "Visit");
        way.Decides("change", "Visit", date: "2026-12-31");
        await way.Answers(sam, "Sam", "Or on Thursday?");
        Assert.True(await Decide(await way.Last(), false));
        Assert.Equal(Tomorrow, (await ana.Event(visit)).StartUtc);
        Assert.Equal(MessageEntry.Dismissed, (await way.Last()).Effect!.Outcome);

        Task<bool> Decide(MessageDto message, bool apply) =>
            ana.Do(service =>
                service.DecideSuggestion(message.Id, new(apply, message.Effect!.Change?.Version), default)
            );
    }

    // With this choice nothing new comes into the planner before the user read it.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task ANewRecordCanWaitForTheUser(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        await ana.Sorts(way.Channel, PreferenceEntry.Review);
        way.Decides(
            "event",
            title: "Dentist",
            date: "2027-01-08",
            start: "15:00",
            location: "12 Main Street"
        );
        await way.Hears("Clinic", "Your appointment is on January 8 at 3 pm.");
        Assert.Empty(await ana.Events("Dentist"));
        var message = await way.Last();
        Assert.Equal(
            (MessageEntry.Offered, null, null, true),
            (message.Effect!.Outcome, message.Effect.ItemId, message.Effect.Change, message.NeedsReview)
        );
        var start = new DateTimeOffset(2027, 1, 8, 20, 0, 0, TimeSpan.Zero);
        Assert.Equal(
            ("Dentist", start, start.AddHours(1), "12 Main Street", MessageHarness.Zone),
            (
                message.Effect.Offer!.Title,
                message.Effect.Offer.StartUtc,
                message.Effect.Offer.EndUtc,
                message.Effect.Offer.Location,
                message.Effect.Offer.Zone
            )
        );
        Assert.Equal(
            (MessageResults.Offered, OutcomeEntry.Ai, null),
            Of(await way.Step(MessageStages.Sorting))
        );

        Assert.True(await ana.Do(service => service.DecideSuggestion(message.Id, new(true), default)));
        var visit = Assert.Single(await ana.Events("Dentist"));
        Assert.Equal((start, "12 Main Street"), (visit.StartUtc, visit.Location));
        message = await way.Last();
        Assert.Equal(
            (MessageEntry.Applied, visit.Id, null, false),
            (message.Effect!.Outcome, message.Effect.ItemId, message.Effect.Offer, message.NeedsReview)
        );
        Assert.Equal(
            visit.Id,
            Assert.Single((await ana.Thread(message.ThreadId!.Value)).Thread.Links).ItemId
        );

        way.Decides("task", title: "Send the form", date: "2027-01-04");
        await way.Hears("Clinic", "Please send us the form by January 4.");
        var form = (await way.Last()).Id;
        Assert.True(await ana.Do(service => service.DecideSuggestion(form, new(false), default)));
        Assert.Empty(await ana.Todos());
        var dismissed = await way.Last();
        Assert.Equal(
            (MessageEntry.Dismissed, null, null),
            (dismissed.Effect!.Outcome, dismissed.Effect.ItemId, dismissed.Effect.Offer)
        );
        // Nothing asks again about what the user did not want.
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Equal(2, app.OpenAi.Prompts.Count);
        await MessageHarness.Refused("message_suggestion_closed", 409, () =>
            ana.Do(service => service.DecideSuggestion(dismissed.Id, new(true), default))
        );
    }

    // ---- each choice counts by itself ----

    // Row by row: what is turned off, what OpenAI would say, and why nothing comes of it. The number is how often it is asked.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task WhatTheUserDidNotChooseDoesNotHappen(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        var rent = await way.Chore("Pay the rent");
        var visit = await ana.Event("Visit", Tomorrow);
        var sam = await way.Writes("Sam", Event, visit);
        await ana.Sorts(way.Channel);

        // The user's own words.
        await Without(settings => settings with { Actions = false });
        way.Understands("done", "Pay the rent");
        await way.Says("the rent is paid");
        Assert.Equal((1, "actions_not_chosen"), (Asked(), await way.Reason(MessageStages.Reply)));
        Assert.False((await ana.Todo(rent)).Completed);

        // The words of a person, which are then sorted.
        await Without(settings => settings with { Confirmations = false });
        way.Decides();
        await way.Answers(sam, "Sam", "I will be there");
        Assert.Null((await ana.Thread(sam)).Thread.ConfirmedUtc);
        Assert.Equal(1, Asked());

        await Without(settings => settings with { Creation = PreferenceEntry.Off });
        way.Decides("task", title: "Call Kim");
        await way.Hears("Kim", "Please call me");
        Assert.Equal((1, "creation_off"), (Asked(), await way.Reason(MessageStages.Sorting)));

        await Without(settings => settings with { Linking = false });
        way.Decides("link", "Pay the rent");
        await way.Hears("Kim", "Did you pay the rent?");
        Assert.Equal((1, "linking_off"), (Asked(), await way.Reason(MessageStages.Sorting)));
        Assert.Null((await way.Last()).Effect);

        await Without(settings => settings with { Suggestions = false });
        way.Decides("change", "Pay the rent", date: "2026-12-30");
        await way.Hears("Kim", "You can pay the rent on Wednesday");
        Assert.Equal(
            (1, MessageResults.Linked, "suggestions_off"),
            (Asked(), (await way.Step(MessageStages.Sorting)).Status, await way.Reason(MessageStages.Sorting))
        );
        Assert.Equal(new DateOnly(2026, 12, 28), (await ana.Todo(rent)).DueDate);

        // Nothing that sorting could do is left, or nobody asked for sorting.
        await Without(settings =>
            settings with
            {
                Creation = PreferenceEntry.Off,
                Linking = false,
                Suggestions = false,
            }
        );
        await way.Hears("Kim", "Hello?");
        Assert.Equal((0, "nothing_chosen"), (Asked(), await way.Reason(MessageStages.Sorting)));
        await Without(settings => settings with { Sorting = false });
        await way.Hears("Kim", "Please call me");
        Assert.Equal((0, "sorting_off"), (Asked(), await way.Reason(MessageStages.Sorting)));

        // A pause stops everything and forgets nothing.
        await Without(settings => settings with { Paused = true });
        await way.Hears("Kim", "Please call me");
        Assert.Equal((0, "paused"), (Asked(), await way.Reason(MessageStages.Sorting)));
        await way.Says("the rent is paid");
        Assert.Equal((0, "paused"), (Asked(), await way.Reason(MessageStages.Reply)));
        await Without(settings => settings);
        way.Decides("task", title: "Call Kim");
        await way.Hears("Kim", "Please call me");
        Assert.Equal((1, "created"), (Asked(), (await way.Step(MessageStages.Sorting)).Status));

        // Without the agreement for this account nothing is read, whatever is chosen.
        await ana.Allow(settings => settings with { Allowed = false }, way.Channel);
        await way.Hears("Kim", "Please call me again");
        Assert.Equal((0, "not_allowed"), (Asked(), await way.Reason(MessageStages.Sorting)));

        int Asked()
        {
            var count = app.OpenAi.Prompts.Count;
            app.OpenAi.Prompts.Clear();
            Assert.Empty(app.OpenAi.Answers);
            return count;
        }

        // Everything is on again but for what the test takes away.
        Task Without(Func<MessageAiRequestDto, MessageAiRequestDto> change) =>
            ana.Allow(
                settings =>
                    change(
                        settings with
                        {
                            Paused = false,
                            Replies = true,
                            Matching = true,
                            Confirmations = true,
                            Actions = true,
                            Relay = true,
                            Sorting = true,
                            Creation = PreferenceEntry.Automatic,
                            Linking = true,
                            Suggestions = true,
                        }
                    ),
                way.Channel
            );
    }

    // The user changes their mind while OpenAI thinks. What it says then does nothing.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task AChoiceThatChangesMeanwhileCounts(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        var rent = await way.Chore("Pay the rent");
        var lunch = await ana.Event("Lunch", Tomorrow);
        var sam = await way.Writes("Sam", Event, lunch);

        await ana.Sorts(way.Channel);
        Meanwhile(settings => settings with { Actions = false });
        way.Understands("done", "Pay the rent");
        await way.Says("the rent is paid");
        Assert.Equal((1, "changed"), (app.OpenAi.Prompts.Count, await way.Reason(MessageStages.Reply)));
        Assert.False((await ana.Todo(rent)).Completed);

        await ana.Sorts(way.Channel);
        Meanwhile(settings => settings with { Confirmations = false, Sorting = false });
        way.Understands("confirm", "Lunch");
        await way.Answers(sam, "Sam", "I will be there");
        Assert.Null((await ana.Thread(sam)).Thread.ConfirmedUtc);
        Assert.Equal((2, "changed"), (app.OpenAi.Prompts.Count, await way.Reason(MessageStages.Reply)));

        await ana.Sorts(way.Channel);
        Meanwhile(settings => settings with { Paused = true });
        way.Decides("task", title: "Call Kim");
        await way.Hears("Kim", "Please call me");
        Assert.Equal((3, "changed"), (app.OpenAi.Prompts.Count, await way.Reason(MessageStages.Sorting)));
        Assert.Single(await ana.Todos());

        void Meanwhile(Func<MessageAiRequestDto, MessageAiRequestDto> change) =>
            app.OpenAi.During = () => ana.Allow(change, way.Channel);
    }

    // ---- when OpenAI does not help ----

    // A request can have cost something, so nobody makes it again. The message is there and says why nothing happened.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task ARequestThatFailedIsNeverMadeAgain(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        await ana.Sorts(way.Channel);
        var ready = app.OpenAi.Current;
        app.OpenAi.Current = new(
            new(false, "openai_model_required", null, null),
            new(false, "openai_model_required", null, null)
        );
        await way.Hears("Kim", "Please call me");
        Assert.Equal(
            (0, "openai_model_required"),
            (app.OpenAi.Prompts.Count, await way.Reason(MessageStages.Sorting))
        );
        app.OpenAi.Current = ready;

        app.OpenAi.Failure = new ApiErrorException("openai_unavailable", 502);
        await way.Hears("Kim", "Please call me, one");
        Assert.Equal(
            (MessageResults.Failed, OutcomeEntry.Ai, "openai_unavailable"),
            Of(await way.Step(MessageStages.Sorting))
        );
        app.OpenAi.Failure = null;
        app.OpenAi.Outputs.Enqueue("no JSON");
        await way.Hears("Kim", "Please call me, two");
        Assert.Equal("openai_invalid_output", await way.Reason(MessageStages.Sorting));

        // The process stops while OpenAI answers. Nobody can know whether it did.
        app.OpenAi.Failure = new InvalidOperationException("The process stopped.");
        await way.Hears("Kim", "Please call me, three");
        app.OpenAi.Failure = null;
        Assert.Equal(MessageResults.Started, (await way.Step(MessageStages.Sorting)).Status);
        await app.Pass(TimeSpan.FromMinutes(10));
        await app.Pass(TimeSpan.FromMinutes(10));
        Assert.Equal(
            (MessageResults.Failed, OutcomeEntry.Ai, "interrupted"),
            Of(await way.Step(MessageStages.Sorting))
        );

        await app.Pass(TimeSpan.FromHours(1));
        Assert.Equal(3, app.OpenAi.Prompts.Count);
        Assert.Empty(await ana.Todos());
        // Every message can be read and answered.
        Assert.Equal(4, (await ana.Threads()).Items.Sum(thread => thread.Unread));
    }

    // The limits are for a person and for a writer. Nobody gets more of them by writing another way.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task ADayHasALimit(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        await ana.Sorts(way.Channel);
        way.Decides();
        await way.Hears("Kim", "One");
        await Count("sorting_sender", 20);
        await way.Hears("Kim", "Two");
        Assert.Equal(
            (1, "reading_limit"),
            (app.OpenAi.Prompts.Count, await way.Reason(MessageStages.Sorting))
        );
        // Somebody else still counts, until the day of the user is used up.
        way.Decides();
        await way.Hears("Lee", "Three");
        Assert.Equal(2, app.OpenAi.Prompts.Count);
        await Count("sorting_all", 1_000);
        await way.Hears("Max", "Four");
        Assert.Equal(
            (2, "reading_limit"),
            (app.OpenAi.Prompts.Count, await way.Reason(MessageStages.Sorting))
        );

        await way.Chore("Pay the rent");
        way.Understands("none");
        await way.Says("hm");
        Assert.Equal(3, app.OpenAi.Prompts.Count);
        await Count("reading", 200);
        await way.Says("the rent is paid");
        Assert.Equal((3, "reading_limit"), (app.OpenAi.Prompts.Count, await way.Reason(MessageStages.Reply)));

        // The page shows how much of each is left.
        var limits = (await ana.Ai()).Limits;
        Assert.Equal((200, 200), Limit(limits.Single(limit => limit.Operation == MessageOperations.Replies)));
        Assert.Equal(
            (1_000, 1_000),
            Limit(limits.Single(limit => limit.Operation == MessageOperations.Sorting && limit.Channel == ""))
        );
        // A new day begins anew.
        await app.Pass(TimeSpan.FromDays(1));
        way.Decides();
        await way.Hears("Kim", "Five");
        Assert.Equal(4, app.OpenAi.Prompts.Count);

        static (int, int) Limit(MessageAiLimitDto limit) => (limit.Used, limit.Limit);

        async Task Count(string kind, int count)
        {
            await using var db = app.Db();
            Assert.NotEqual(
                0,
                await db
                    .Counters.Where(row => row.Kind == kind)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.Count, count))
            );
        }
    }

    // Somebody whom the user blocked reaches neither them nor OpenAI, and one user's choices say nothing about another's.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task ABlockedPersonIsReadByNobody(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        await ana.Sorts(way.Channel);
        way.Decides();
        await way.Hears("Kim", "Hello");
        var kim = (await ana.Thread((await way.Last()).ThreadId!.Value)).Thread.ParticipantId!.Value;
        await ana.Do(service => service.BlockParticipant(kim, new(true), default));
        await way.Hears("Kim", "Please call me");
        Assert.Single(app.OpenAi.Prompts);
        Assert.Equal("Hello", (await way.Last()).Text);
        await ana.Do(service => service.BlockParticipant(kim, new(false), default));
        way.Decides();
        await way.Hears("Kim", "Thank you");
        Assert.Equal(("Thank you", 2), ((await way.Last()).Text, app.OpenAi.Prompts.Count));
    }

    // ---- a person whom the user does not want to hear ----

    // Nothing that they write is kept, on any channel. The block stays on a list of its own, so that the user can take it back
    // also after the conversation is gone.
    [PlanningTheory]
    [MemberData(nameof(Ways))]
    public async Task ABlockedPersonIsHeardAgainOnlyWhenTheUserSaysSo(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var (app, ana) = (way.App, way.Owner);
        var lunch = await ana.Event("Lunch", app.Clock.Now.AddHours(4));
        var sam = await way.Writes("Sam", Event, lunch);
        await way.Answers(sam, "Sam", "See you there");
        var person = Assert.Single((await ana.Thread(sam)).Thread.People);
        Assert.Equal(("Sam Guest", way.Channel, false), (person.Name, person.Channel, person.Blocked));
        Assert.Empty(await ana.Do(service => service.Blocked(default)));

        Assert.True(await ana.Do(service => service.BlockParticipant(person.Id, new(true), default)));
        var thread = (await ana.Thread(sam)).Thread;
        Assert.Equal((true, "closed"), (Assert.Single(thread.People).Blocked, thread.State));
        await way.Answers(sam, "Sam", "Are you there?");
        Assert.Equal((0, false), (thread.Unread, thread.NeedsReview));
        Assert.DoesNotContain((await ana.Threads()).Items, row =>
            row.LastText?.Contains("Are you there?") == true
        );
        Assert.Equal(
            person with
            {
                Blocked = true,
            },
            Assert.Single(await ana.Do(service => service.Blocked(default)))
        );
        Assert.Empty(await app.User().Do(service => service.Blocked(default)));

        Assert.True(await ana.Do(service => service.BlockParticipant(person.Id, new(false), default)));
        Assert.Empty(await ana.Do(service => service.Blocked(default)));
        await way.Hears("Sam", "Hello again");
        Assert.Contains((await ana.Threads()).Items, row => row.LastText == "Hello again");
    }
}
