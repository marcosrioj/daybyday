using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// Service numbers: who has one, what happens when it leaves its user, and what an admin sees.
[Collection("planning")]
public sealed class SmsNumberTests(PlanningDatabase database)
{
    private const string First = "+16045550200";
    private const string Second = "+16045550201";
    private const string Ana = "+14165550210";
    private const string Ben = "+14165550211";
    private const string Sam = "+15145550220";
    private const string Event = ConversationEntry.Event;

    [PlanningFact]
    public async Task ANumberHasOneUserAndAUserHasOneNumber()
    {
        await using var app = await MessageHarness.Start(database);
        var (ana, ben) = (app.User(), app.User());
        var first = await app.SimulatedLine("First");
        var second = await app.SimulatedLine("Second");
        await app.Assign(first, ana);
        // Saying the same twice changes nothing.
        await app.Assign(first, ana);
        await MessageHarness.Refused("sms_line_assigned", 409, () => app.Assign(first, ben));
        await MessageHarness.Refused("sms_user_has_number", 409, () => app.Assign(second, ana));
        await MessageHarness.Refused("sms_line_missing", 404, () => app.Assign(Guid.NewGuid(), ben));
        await MessageHarness.Refused("sms_user_missing", 404, () =>
            app.Admin(service => service.AssignLine(second, new(Guid.NewGuid(), false), default))
        );

        // Two admins give the same number to two people at the same moment.
        var people = Enumerable.Range(0, 6).Select(_ => app.User()).ToArray();
        var third = await app.SimulatedLine("Third");
        var results = await Task.WhenAll(
            people.Select(person => Record.ExceptionAsync(() => app.Assign(third, person)))
        );
        Assert.Single(results, error => error == null);
        Assert.All(results.OfType<Exception>(), error => Assert.Equal("sms_line_assigned", error.Message));
        // And two numbers to one person.
        var (fourth, fifth) = (await app.SimulatedLine("Fourth"), await app.SimulatedLine("Fifth"));
        results = await Task.WhenAll(
            new[] { fourth, fifth }.Select(line => Record.ExceptionAsync(() => app.Assign(line, ben)))
        );
        Assert.Single(results, error => error == null);

        var overview = await app.Admin(service => service.Overview(default));
        Assert.Equal(5, overview.Lines.Length);
        Assert.Equal(ana.Id, overview.Lines[0].Assignment!.UserId);
        Assert.Null(overview.Lines[1].Assignment);
        Assert.All(overview.Lines, line => Assert.DoesNotMatch(@"\d{7}", line.MaskedNumber));
    }

    [PlanningFact]
    public async Task ANumberThatIsNotActiveIsGivenToNobody()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        var line = await app.SimulatedLine();
        await Change(1, LineEntry.Suspended);
        await MessageHarness.Refused("sms_line_not_active", 409, () => app.Assign(line, ana));
        await MessageHarness.Refused("revision_conflict", 409, () => Change(1, LineEntry.Active));
        await Change(2, LineEntry.Active);
        await app.Assign(line, ana);
        await MessageHarness.Refused("sms_line_assigned", 409, () => Change(3, LineEntry.Retired));
        await app.Admin(service => service.EndAssignment(line, default));
        Assert.False(await app.Admin(service => service.EndAssignment(line, default)));
        await Change(4, LineEntry.Retired);
        await MessageHarness.Refused("invalid_message", 422, () => Change(5, LineEntry.Active));

        Task Change(int version, string status) =>
            app.Admin(service =>
                service.UpdateLine(
                    line,
                    new(version, "Pilot", status, LineEntry.NotRequired, "Simulation", true),
                    default
                )
            );
    }

    // A person answers long after the number went to someone else. The answer is for the earlier user, so the present one
    // must not read it, even when the same person is their participant too.
    [PlanningFact]
    public async Task ALateReplyAfterTheNumberChangedHandsReachesNobody()
    {
        await using var app = await MessageHarness.StartLive(database);
        var ana = await app.LiveOwner(Ana, First);
        var sam = await ana.Friend("Sam", Sam);
        var sent = await ana.Invite(await ana.Event("Lunch", MessageHarness.Morning.AddDays(1)), sam);
        await app.Tick();

        await using var db = app.Db();
        var line = await db.Lines.Select(row => row.Id).SingleAsync();
        await app.Admin(service => service.EndAssignment(line, default));
        Assert.Equal("closed", (await ana.Thread(sent.ThreadId)).Problem);
        Assert.Equal("no_number", (await ana.Status()).Problem);
        await app.Receive(Sam, "CONFIRM");
        Assert.Equal(["unassigned"], await Outcomes());

        var ben = app.User();
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => app.Assign(line, ben));
        Assert.Equal("sms_line_quarantined", refused.Message);
        Assert.InRange(((DateTimeOffset)refused.Details!["untilUtc"]! - app.Clock.Now).TotalDays, 89.9, 90);
        await app.Pass(TimeSpan.FromDays(91));
        await app.Assign(line, ben);
        app.Caller.SignedInUtc = app.Clock.Now;
        await ben.Connect(Ben, FakeTwilio.PasscodeOfTheProvider);
        await app.Receive(Sam, "Private words for Ana");
        // The same person becomes a participant of the new user, who wrote nothing to them yet.
        var his = await ben.Friend("Samuel", Sam);
        await app.Receive(Sam, "Private words for Ana");
        await app.Receive(Sam, "More private words");
        await app.Tick();
        Assert.Empty(await ben.Reviews());
        Assert.Empty(await ana.Reviews());
        Assert.Single(app.Twilio.Outbound);
        // What belonged to nobody goes after a month, so the first one is no longer there.
        Assert.Equal(["earlier_user", "earlier_user", "earlier_user"], await Outcomes());
        Assert.Equal(0, (await ben.Threads()).Total);
        Assert.Equal(0, await db.Receipts.IgnoreQueryFilters().CountAsync(row => row.Payload != null));

        // Three months later the present user writes to them, and an answer is for that message.
        await ben.Invite(await ben.Event("Training", app.Clock.Now.AddDays(1)), his);
        await app.Tick();
        await app.Receive(Sam, "Which gate?");
        await app.Tick();
        Assert.Contains("Which gate?", (await ben.Last(Ben)).Text);
        Assert.DoesNotContain(await ben.Letters(), letter => letter.Text.Contains("rivate words"));
        // An opt-out never waits for any of this.
        await app.Receive(Sam, "STOP");
        Assert.True(Assert.Single((await ben.Status()).Participants).Suppressed);
        Assert.Equal(2, (await app.Admin(service => service.Overview(default))).Lines[0].Generation);

        Task<string[]> Outcomes() =>
            db
                .Receipts.IgnoreQueryFilters()
                .OrderBy(row => row.CreatedUtc)
                .Select(row => row.Outcome!)
                .ToArrayAsync();
    }

    [PlanningFact]
    public async Task AnAnswerCountsOnlyOnTheNumberThatAsked()
    {
        await using var app = await MessageHarness.StartLive(database);
        var ana = await app.LiveOwner(Ana, First);
        var ben = await app.LiveOwner(Ben, Second);
        var hers = await ana.Friend("Sam", Sam);
        await ben.Friend("Samuel", Sam);
        var visit = await ana.Event("Lunch", MessageHarness.Morning.AddDays(1));
        var sent = await ana.Invite(visit, hers);
        await app.Tick();
        await app.Receive(Sam, "CONFIRM", to: Second);
        await app.Tick();
        Assert.Null((await ana.Thread(sent.ThreadId)).Thread.ConfirmedUtc);
        // For the user of the other number it is the first word of somebody who was asked nothing.
        var free = Assert.Single((await ben.Threads()).Items);
        Assert.Equal(
            (null, "CONFIRM", null, 1),
            (free.ItemKind, free.LastText, free.ConfirmedUtc, free.Unread)
        );
        Assert.Empty(await ana.Reviews());
        // It counts where it belongs.
        await app.Receive(Sam, "CONFIRM", to: First);
        await app.Tick();
        Assert.NotNull((await ana.Thread(sent.ThreadId)).Thread.ConfirmedUtc);
    }

    [PlanningFact]
    public async Task ASuspendedNumberSendsNothingAndStillHearsAnOptOut()
    {
        await using var app = await MessageHarness.StartLive(database);
        var ana = await app.LiveOwner(Ana, First);
        var sam = await ana.Friend("Sam", Sam);
        await using var db = app.Db();
        var line = await db.Lines.Select(row => row.Id).SingleAsync();
        await app.Assign(line, ana, suspended: true);
        Assert.True((await ana.Status()).ServiceNumber!.Suspended);
        await ana.Invite(await ana.Event("Lunch", MessageHarness.Morning.AddDays(1)), sam);
        await app.Tick();
        Assert.Equal("number_not_ready", (await ana.Last(Sam)).Reason);
        Assert.Empty(app.Twilio.Outbound);
        await app.Receive(Sam, "STOP");
        await app.Assign(line, ana);
        await app.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal("opted_out", (await ana.Last(Sam)).Reason);
        Assert.Empty(app.Twilio.Outbound);
    }

    // Two service numbers that write to each other would never stop.
    [PlanningFact]
    public async Task AServiceNumberIsNeverADestination()
    {
        await using var app = await MessageHarness.StartLive(database);
        var ana = await app.LiveOwner(Ana, First);
        await app.TwilioLine(Second);
        await MessageHarness.Refused("sms_number_invalid", 422, () => ana.Guest("Robot", Second));
        await MessageHarness.Refused("sms_number_invalid", 422, () => ana.Guest("Myself", First));
        await MessageHarness.Refused("sms_number_invalid", 422, () => ana.Ask(Second));
        // Numbers of other countries share the prefix, and fictional ones reach nobody.
        foreach (
            var number in new[]
            {
                "+12125550220",
                "+18765550220",
                "+18005550220",
                "+442079460000",
                "+14165550110",
            }
        )
        {
            await MessageHarness.Refused("sms_number_invalid", 422, () => ana.Guest("Someone", number));
        }
        await MessageHarness.Refused("invalid_message", 422, () => app.TwilioLine("+12125550200"));
        await MessageHarness.Refused("sms_line_exists", 409, () => app.TwilioLine(Second));

        // The number of a participant that later becomes a service number gets nothing more.
        var lee = await ana.Friend("Lee", "+16045550202");
        await ana.Invite(await ana.Event("Lunch", MessageHarness.Morning.AddDays(1)), lee);
        await app.TwilioLine("+16045550202");
        await app.Tick();
        Assert.Empty(app.Twilio.Outbound);
        Assert.Equal((MessageStates.Cancelled, "phone_changed"), State(await ana.Last("+16045550202")));

        static (string, string?) State(MessageHarness.Letter letter) => (letter.State, letter.Reason);
    }

    // What an admin does leaves a trace without a full number, and an admin sees counts and never a text or a person.
    [PlanningFact]
    public async Task AnAdminSeesTheStateOfTheInstallationAndNoConversation()
    {
        await using var app = await MessageHarness.StartLive(database);
        var ana = await app.LiveOwner(Ana, First);
        var sam = await ana.Friend("Samantha", Sam);
        await ana.Invite(
            await ana.Event("Secret title", MessageHarness.Morning.AddDays(1)),
            sam,
            "Secret words",
            title: true
        );
        app.Twilio.Answers.Enqueue(FakeTwilio.Refused(400, 30034));
        await app.Tick();
        await ana.Invite(await ana.Event("Second", MessageHarness.Morning.AddDays(1)), sam);
        app.Twilio.Answers.Enqueue(app.Twilio.Lost(taken: false));
        await app.Tick(maintain: true);

        var overview = await app.Admin(service => service.Overview(default));
        var text = System.Text.Json.JsonSerializer.Serialize(overview);
        foreach (
            var secret in new[]
            {
                "Samantha",
                "Secret",
                Sam,
                Ana,
                First,
                "Private",
                FakeTwilio.Secret,
                FakeTwilio.Signing,
                FakeTwilio.Key,
            }
        )
        {
            Assert.DoesNotContain(secret, text);
        }
        Assert.All(overview.Checks, check => Assert.True(check.Ready, check.Code));
        Assert.Equal(
            (
                "https://machine.example.test/api/sms/inbound",
                "https://machine.example.test/api/sms/status/{attemptRef}"
            ),
            (overview.Endpoints.InboundUrl, overview.Endpoints.StatusUrl)
        );
        Assert.Equal(1, overview.Backlog.Uncertain);
        Assert.Equal(
            [("no_answer", null), ("unregistered", 30034)],
            overview.Errors.Select(error => (error.Reason, error.Code)).OrderBy(pair => pair.Reason)
        );
        Assert.Equal(
            [UsageEntry.Carrier, UsageEntry.Number, UsageEntry.Outbound, UsageEntry.Verification],
            overview.Usage.Select(row => row.Category).Order(StringComparer.Ordinal)
        );

        var audit = (await app.Activity(app.AdminId)).Items;
        Assert.Equal(
            ["sms_line_assign", "sms_line_update", "sms_line_create"],
            audit.Where(item => item.Action.StartsWith("sms_")).Select(item => item.Action)
        );
        Assert.DoesNotContain(First, System.Text.Json.JsonSerializer.Serialize(audit));
        Assert.All(audit.Where(item => item.Action.StartsWith("sms_")), item =>
            Assert.Equal("succeeded", item.Status)
        );
    }

    [PlanningFact]
    public async Task ChargesOfAnInvoiceTakeThePlaceOfTheirEstimate()
    {
        await using var app = await MessageHarness.StartLive(database);
        await app.LiveOwner(Ana, First);
        await app.TwilioLine(Second);
        await app.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal((2 * 1_150_000, true), await Number());
        await Charge("2026-12", UsageEntry.Number, 2_500_000);
        Assert.Equal((2_500_000, false), await Number());
        // Once more with the right amount, and a rent that was counted twice does not come back.
        await Charge("2026-12", UsageEntry.Number, 2_400_000);
        await app.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal((2_400_000, false), await Number());
        // The next month starts with an estimate again.
        await app.Pass(TimeSpan.FromDays(5));
        Assert.Equal(
            2 * 1_150_000,
            (await app.Admin(service => service.Overview(default))).Spending.SpentMicros
        );
        await MessageHarness.Refused("invalid_message", 422, () => Charge("2027-02", UsageEntry.Number, 1));
        await MessageHarness.Refused("invalid_message", 422, () => Charge("2026-12", UsageEntry.Outbound, 1));
        await MessageHarness.Refused("invalid_message", 422, () => Charge("2026-12", UsageEntry.Number, -1));

        Task Charge(string month, string category, long amount) =>
            app.Admin(service => service.RecordCharge(new(month, category, "USD", amount), default));

        async Task<(long, bool)> Number()
        {
            var row = (await app.Admin(service => service.Overview(default))).Usage.Single(item =>
                item.Category == UsageEntry.Number && item.Month == "2026-12"
            );
            return (row.EstimatedMicros + row.ActualMicros, row.EstimatedMicros > 0);
        }
    }
}
