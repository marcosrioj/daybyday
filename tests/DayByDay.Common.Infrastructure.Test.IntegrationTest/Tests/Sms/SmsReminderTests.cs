using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Models.Sms.Constants;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Sms;

// Reminders to the owner's own phone and what the owner can answer: always from the record as it is at that moment.
[Collection("planning")]
public sealed class SmsReminderTests(PlanningDatabase database)
{
    private const string Ana = "+14165550110";
    private const string Task = ConversationEntry.Task;
    private const string Event = ConversationEntry.Event;

    // Two in the afternoon in Toronto, four hours after the clock of the harness starts.
    private static readonly DateTimeOffset Afternoon = SmsHarness.Morning.AddHours(4);

    [PlanningFact]
    public async Task AReminderIsAskedForByItemAndGoesOutOnce()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var visit = await ana.Event("Dentist", Afternoon);
        await ana.Event("Nothing was asked for this one", Afternoon);
        await ana.Remind(Event, visit);
        await app.Tick();
        Assert.Empty(await ana.Letters());
        Assert.Equal(Afternoon.AddHours(-1), (await Reminder(ana, Event, visit)).DueUtc);

        await app.Pass(TimeSpan.FromHours(3));
        var (letter, code) = await ana.Last(Ana);
        // The person chose to see titles.
        Assert.Equal(
            $"DayByDay reminder: Dentist - Mon, Dec 28, 2:00 pm. Text back SNOOZE {code} 30."
                + " Reply STOP to opt out, HELP for help.",
            letter.Text
        );
        await app.Settle();
        await app.Pass(TimeSpan.FromMinutes(20));
        Assert.Single(await ana.Letters());
        Assert.Equal("announced", (await Reminder(ana, Event, visit)).Reason);
        Assert.Equal(ConversationEntry.Personal, Assert.Single((await ana.Threads()).Items).Kind);
    }

    [PlanningFact]
    public async Task AReminderFollowsEveryChangeOfTheRecord()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var visit = await ana.Event("Dentist", Afternoon);
        await ana.Remind(Event, visit, lead: 30);
        await app.Tick();

        // Later, and then earlier than now less the lead.
        await ana.Change(visit, item =>
            item with
            {
                StartUtc = Afternoon.AddHours(2),
                EndUtc = Afternoon.AddHours(3),
            }
        );
        await app.Pass(TimeSpan.FromHours(4));
        Assert.Empty(await ana.Letters());
        Assert.Equal(Afternoon.AddMinutes(90), (await Reminder(ana, Event, visit)).DueUtc);
        await app.Pass(TimeSpan.FromMinutes(91));
        Assert.Contains("4:00 pm", (await ana.Last(Ana)).Letter.Text);
        await app.Settle();

        // The same reminder announces the new time again.
        await ana.Change(visit, item =>
            item with
            {
                StartUtc = Afternoon.AddHours(4),
                EndUtc = Afternoon.AddHours(5),
            }
        );
        await app.Pass(TimeSpan.FromMinutes(16));
        await app.Pass(TimeSpan.FromMinutes(104));
        Assert.Contains("6:00 pm", (await ana.Last(Ana)).Letter.Text);
        Assert.Equal(2, (await ana.Letters()).Length);

        // Nothing more once it is gone.
        var gone = await ana.Event("Cancelled visit", app.Clock.Now.AddHours(2));
        await ana.Remind(Event, gone);
        await app.Tick();
        await ana.DeleteEvent(gone);
        await app.Pass(TimeSpan.FromMinutes(70));
        await app.Settle();
        Assert.Equal(2, (await ana.Letters()).Length);
    }

    [PlanningFact]
    public async Task ATextThatWaitsIsNotSentAfterTheRecordChanged()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var chore = await ana.Todo("Renew the passport", new(2026, 12, 29));
        await ana.Remind(Task, chore);
        app.Settings[Variables.SmsStop] = "1";
        await app.Pass(TimeSpan.FromHours(22));
        // The switch keeps even the text from being written.
        Assert.Equal("stopped", (await Reminder(ana, Task, chore)).Reason);
        Assert.Empty(await ana.Letters());

        // Written before the task was done, and still waiting when it is.
        app.Settings[Variables.SmsStop] = "0";
        // One cent does not pay for one segment.
        app.Settings[Variables.SmsBudget] = "1";
        await app.Pass(TimeSpan.FromMinutes(2));
        Assert.Equal((SmsStates.Pending, "budget"), await End(ana));
        await Complete(app, ana, chore);
        app.Settings[Variables.SmsBudget] = "1000";
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Equal((SmsStates.Cancelled, "item_changed"), await End(ana));

        static async Task<(string, string?)> End(SmsOwner owner)
        {
            var letter = Assert.Single(await owner.Letters());
            return (letter.State, letter.Reason);
        }
    }

    // The text was cancelled because its words were old. The reminder still counts, so it is written with the new ones.
    [PlanningFact]
    public async Task ATextThatWaitedIsWrittenAgainWhenOnlyTheTitleChanged()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var visit = await ana.Event("Dentist", Afternoon);
        await ana.Remind(Event, visit, lead: 180);
        app.Settings[Variables.SmsBudget] = "1";
        await app.Pass(TimeSpan.FromHours(1));
        var first = (await ana.Last(Ana)).Letter;
        Assert.Equal(SmsStates.Pending, first.State);
        Assert.Contains("Dentist - ", first.Text);

        await ana.Change(visit, item => item with { Title = "Dentist, second floor" });
        app.Settings[Variables.SmsBudget] = "1000";
        await app.Pass(TimeSpan.FromHours(1));
        await app.Settle();
        await app.Pass(TimeSpan.FromMinutes(20));
        var letters = await ana.Letters();
        Assert.Equal(
            [(first.Id, SmsStates.Cancelled), (letters[1].Id, SmsStates.Delivered)],
            letters.Select(letter => (letter.Id, letter.State))
        );
        Assert.Contains("Dentist, second floor - ", letters[1].Text);
        // Once, and not again after it arrived.
        await ana.Change(visit, item => item with { Title = "Dentist, third floor" });
        await app.Pass(TimeSpan.FromMinutes(20));
        Assert.Equal(2, (await ana.Letters()).Length);
    }

    [PlanningFact]
    public async Task DoneCompletesASimpleTaskOnceAndLeavesATrace()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var chore = await ana.Todo("Renew the passport", new(2026, 12, 28));
        await Remind(app, ana, chore);
        var (letter, code) = await ana.Last(Ana);
        Assert.Contains($"Text back DONE {code}, or SNOOZE {code} 30.", letter.Text);
        await ana.Says($"done {code.ToLowerInvariant()}");
        var done = await ana.Todo(chore);
        Assert.True(done.Completed);
        await ana.Says($"DONE {code}");
        Assert.Equal("used_code", Assert.Single(await ana.Reviews()).Reason);
        Assert.Equal(done.Etag, (await ana.Todo(chore)).Etag);
        // The activity names the channel and the task, and neither the text nor the code.
        var entry = (await app.Activity(ana.Id)).Items.Single(item => item.Action == "task_completion");
        Assert.Equal("sms", entry.Source);
        Assert.Contains(chore, entry.Target);
        Assert.DoesNotContain(code, System.Text.Json.JsonSerializer.Serialize(await app.Activity(ana.Id)));
    }

    // Completing a repeating task or one with open steps means more than one word can say, so the person signs in for it.
    [PlanningFact]
    public async Task DoneLeavesEverythingElseToTheSignedInPerson()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var weekly = await ana.Todo("Water the plants", new(2026, 12, 28), "FREQ=WEEKLY");
        await Remind(app, ana, weekly);
        var repeating = await ana.Last(Ana);
        Assert.DoesNotContain("DONE", repeating.Letter.Text);
        await ana.Says($"DONE {repeating.Code}");

        var steps = await ana.Todo("Pack for the trip", new(2026, 12, 28));
        var list = (await ana.Todo(steps)).ListId;
        await app.As<ITaskChecklistService, string>(ana.Id, service =>
            service.Add(steps, null, new("Passport"), default)
        );
        await Remind(app, ana, steps);
        await ana.Says($"DONE {(await ana.Last(Ana)).Code}");

        var visit = await ana.Event("Dentist", app.Clock.Now.AddMinutes(30));
        await ana.Remind(Event, visit);
        await app.Tick();
        await ana.Says($"DONE {(await ana.Last(Ana)).Code}");

        Assert.Equal(3, (await ana.Reviews()).Length);
        Assert.All(await ana.Reviews(), message => Assert.Equal("needs_sign_in", message.Reason));
        Assert.False((await ana.Todo(weekly)).Completed);
        Assert.Equal(new DateOnly(2026, 12, 28), (await ana.Todo(weekly)).DueDate);
        Assert.False((await ana.Todo(steps)).Completed);
        Assert.False((await ana.Event(visit)).Completed);
        Assert.Equal(list, (await ana.Todo(steps)).ListId);
    }

    [PlanningFact]
    public async Task SnoozeRepeatsTheReminderAndMovesNeitherTheTaskNorTheEvent()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var visit = await ana.Event("Dentist", Afternoon);
        await ana.Remind(Event, visit, lead: 120);
        await app.Pass(TimeSpan.FromHours(2));
        var before = await ana.Event(visit);
        await app.Settle();
        var code = (await ana.Last(Ana)).Code;
        var asked = app.Clock.Now;
        await ana.Says($"SNOOZE {code} 45");
        Assert.Equal(before, await ana.Event(visit));
        await app.Pass(TimeSpan.FromMinutes(40));
        Assert.Single(await ana.Letters());
        await app.Pass(TimeSpan.FromMinutes(5));
        var again = await ana.Last(Ana);
        Assert.Equal(2, (await ana.Letters()).Length);
        Assert.NotEqual(code, again.Code);
        Assert.True(app.Clock.Now >= asked.AddMinutes(45));

        // After the start it would help nobody.
        await ana.Says($"SNOOZE {again.Code} 90");
        Assert.Equal("too_late", Assert.Single(await ana.Reviews()).Reason);
        await app.Pass(TimeSpan.FromMinutes(90));
        Assert.Equal(2, (await ana.Letters()).Length);
    }

    [PlanningFact]
    public async Task OneDateOfARepeatingEventHasItsOwnReminder()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var series = await ana.Event("Yoga", Afternoon, recurrence: "daily");
        await SmsHarness.Refused("sms_occurrence_required", 409, () => ana.Remind(Event, series));
        var dates = await app.As<ICalendarService, Models.Planning.Dtos.Calendar.CalendarPageDto>(
            ana.Id,
            service => service.List(new(2026, 12, 28), new(2026, 12, 31), SmsHarness.Zone, default)
        );
        var second = dates.Events[1];
        Assert.Equal(Afternoon.AddDays(1), second.StartUtc);
        await ana.Remind(Event, second.Id);
        await app.Pass(TimeSpan.FromHours(3));
        Assert.Empty(await ana.Letters());
        await app.Pass(TimeSpan.FromHours(24));
        Assert.Contains("Yoga - Tue, Dec 29, 2:00 pm", (await ana.Last(Ana)).Letter.Text);
        await app.Pass(TimeSpan.FromHours(24));
        Assert.Single(await ana.Letters());
    }

    [PlanningFact]
    public async Task QuietHoursPauseAndDisconnectingHoldEveryReminder()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        // 07:30 in Toronto on the next day, so one hour before is still quiet.
        var early = await ana.Event("Flight", new(2026, 12, 29, 13, 30, 0, TimeSpan.Zero));
        await ana.Remind(Event, early);
        await app.Pass(TimeSpan.FromHours(21));
        Assert.Empty(await ana.Letters());
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Contains("Flight - Tue, Dec 29, 8:30 am", (await ana.Last(Ana)).Letter.Text);
        await app.Settle();

        await ana.Choose(settings => settings with { Paused = true });
        var lunch = await ana.Event("Lunch", app.Clock.Now.AddHours(2));
        await ana.Remind(Event, lunch);
        await app.Pass(TimeSpan.FromMinutes(75));
        Assert.Single(await ana.Letters());
        Assert.Equal("paused", (await Reminder(ana, Event, lunch)).Reason);
        await ana.Choose(settings => settings);
        await app.Pass(TimeSpan.FromMinutes(2));
        Assert.Equal(2, (await ana.Letters()).Length);

        var walk = await ana.Event("Walk", app.Clock.Now.AddHours(2));
        await ana.Remind(Event, walk);
        await ana.Do(service => service.Disconnect(default));
        await app.Pass(TimeSpan.FromMinutes(70));
        Assert.Equal(2, (await ana.Letters()).Length);
        Assert.Null((await ana.Status()).Phone);
    }

    // Consent for each purpose is a choice of its own, and a phone starts without any.
    [PlanningFact]
    public async Task EachChoiceOfTheOwnerCountsForItself()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = app.User();
        await app.Assign(await app.SimulatedLine(), ana);
        Assert.True(await ana.Prove(await ana.Ask(Ana)));
        var phone = (await ana.Status()).Phone!;
        Assert.False(phone.Reminders || phone.Commands || phone.Forwarding || phone.Previews);
        var visit = await ana.Event("Dentist", Afternoon);
        await SmsHarness.Refused("sms_reminders_off", 409, () => ana.Remind(Event, visit));

        // Only reminders: no title and no command in the text, and a reply does nothing.
        await ana.Choose(settings =>
            settings with
            {
                Commands = false,
                Forwarding = false,
                Previews = false,
            }
        );
        await ana.Remind(Event, visit);
        await app.Pass(TimeSpan.FromHours(3));
        var letter = (await ana.Last(Ana)).Letter;
        Assert.Equal(
            "DayByDay reminder: an event on Mon, Dec 28, 2:00 pm. Reply STOP to opt out, HELP for help.",
            letter.Text
        );
        await using var db = app.Db(ana.Id);
        Assert.Equal(
            [SmsPurposes.Reminders, SmsPurposes.Verification],
            await db.Consents.Where(row => row.Granted).Select(row => row.Purpose).Order().ToArrayAsync()
        );

        // Turning it off again is recorded too, and nothing more goes out.
        await ana.Choose(settings =>
            settings with
            {
                Reminders = false,
                Commands = false,
                Forwarding = false,
                Previews = false,
            }
        );
        await ana.Change(visit, item =>
            item with
            {
                StartUtc = Afternoon.AddHours(2),
                EndUtc = Afternoon.AddHours(3),
            }
        );
        await app.Pass(TimeSpan.FromHours(2));
        Assert.Single(await ana.Letters());
        Assert.Equal(
            1,
            await db.Consents.CountAsync(row => row.Purpose == SmsPurposes.Reminders && !row.Granted)
        );
    }

    // The clocks change on 14 March 2027. The appointment keeps its time on the wall, and the reminder keeps its lead.
    [PlanningFact]
    public async Task AReminderKeepsTheWallClockAcrossTheDaylightSavingChange()
    {
        await using var app = await SmsHarness.Start(database);
        app.Clock.Now = new(2027, 3, 13, 20, 0, 0, TimeSpan.Zero);
        await app.Tick(maintain: true);
        var ana = await app.Owner(Ana);
        var chore = await ana.Todo("Change the clocks", new(2027, 3, 14));
        await ana.Remind(Task, chore, lead: 0);
        await app.Tick();
        // Nine in the morning is 13:00 UTC from that day on, and was 14:00 UTC on the day before.
        Assert.Equal(new(2027, 3, 14, 13, 0, 0, TimeSpan.Zero), (await Reminder(ana, Task, chore)).DueUtc);
        await app.Pass(TimeSpan.FromHours(16));
        Assert.Empty(await ana.Letters());
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Contains("Change the clocks - Sun, Mar 14", (await ana.Last(Ana)).Letter.Text);
    }

    private static async Task<Models.Sms.Dtos.Sms.SmsReminderDto> Reminder(
        SmsOwner owner,
        string kind,
        string id
    ) => (await owner.Do(service => service.Item(kind, id, default))).Reminder!;

    // Asks for a reminder of a task whose own reminder is due in a minute, and lets it go out.
    private static async Task Remind(SmsHarness app, SmsOwner owner, string task)
    {
        var item = await owner.Todo(task);
        await app.As<ITasksService, string>(owner.Id, service =>
            service.Update(
                task,
                new TaskUpdateRequestDto(
                    item.Etag,
                    item.ListId,
                    item.Title,
                    item.Description,
                    item.DueDate,
                    false,
                    Reminders: [new TaskReminderDto(app.Clock.Now.AddMinutes(1))],
                    Recurrence: item.Recurrence
                ),
                default
            )
        );
        await owner.Remind(Task, task);
        await app.Pass(TimeSpan.FromMinutes(2));
    }

    private static async Task Complete(SmsHarness app, SmsOwner owner, string task)
    {
        var item = await owner.Todo(task);
        await app.As<ITasksService, string>(owner.Id, service =>
            service.SetCompletion(task, new(item.Etag, item.ListId, item.DueDate, true), default)
        );
    }
}
