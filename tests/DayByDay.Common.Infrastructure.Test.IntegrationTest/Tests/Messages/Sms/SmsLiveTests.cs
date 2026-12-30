using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Sms;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// Live mode with the real Twilio adapter and the official SDK in front of a fake Twilio: what is asked for, what the
// provider reports and what happens when an answer is late, repeated, contradictory or lost.
[Collection("planning")]
public sealed class SmsLiveTests(PlanningDatabase database)
{
    // Numbers that belong to nobody. Live mode refuses the fictional ones, and nothing leaves the machine.
    private const string Service = "+16045550200";
    private const string Ana = "+14165550210";
    private const string Ben = "+14165550211";
    private const string Sam = "+15145550220";
    private static readonly DateTimeOffset Tomorrow = MessageHarness.Morning.AddHours(28);

    private static async Task<(MessageOwner Ana, Guid Sam, Guid Thread)> Invited(
        MessageHarness app,
        string text = ""
    )
    {
        var ana = await app.LiveOwner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var sent = await ana.Invite(await ana.Event("Private title", Tomorrow), sam, text);
        return (ana, sam, sent.ThreadId);
    }

    private static async Task<(string, string?)> State(MessageOwner owner, string number = Sam)
    {
        var letter = (await owner.Last(number));
        return (letter.State, letter.Reason);
    }

    [PlanningFact]
    public async Task ARequestPinsTheNumberAndCarriesNothingPrivateInItsAddress()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        app.Twilio.Requests.Clear();
        await app.Tick();
        var request = Assert.Single(app.Twilio.Requests);
        Assert.Equal(
            ("POST", $"/2010-04-01/Accounts/{FakeTwilio.Account}/Messages.json"),
            (request.Method, request.Path)
        );
        Assert.Equal(
            "Basic "
                + Convert.ToBase64String(
                    System.Text.Encoding.UTF8.GetBytes($"{FakeTwilio.Key}:{FakeTwilio.Secret}")
                ),
            request.Authorization
        );
        // The service holds the opt-outs, and From keeps the sender that the person agreed to.
        Assert.Equal(
            (Service, FakeTwilio.Service, Sam),
            (request.Form["From"], request.Form["MessagingServiceSid"], request.Form["To"])
        );
        Assert.Equal((await ana.Last(Sam)).Text, request.Form["Body"]);
        Assert.Equal("14400", request.Form["ValidityPeriod"]);
        Assert.Matches(
            $@"\Ahttps://machine\.example\.test/api/sms/status/[0-9a-f]{{32}}\z",
            request.Form["StatusCallback"]
        );
        Assert.Equal(
            [
                "Body",
                "From",
                "MessagingServiceSid",
                "ShortenUrls",
                "SmartEncoded",
                "StatusCallback",
                "To",
                "ValidityPeriod",
            ],
            request.Form.Keys.Order(StringComparer.Ordinal)
        );
    }

    [PlanningFact]
    public async Task OneConversationWorksThroughSignedMessagesAndReports()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, thread) = await Invited(app);
        await app.Tick();
        var message = Assert.Single(app.Twilio.Outbound);
        Assert.Equal((MessageStates.Accepted, null), await State(ana));
        await app.Report(message, "sent");
        Assert.Equal((MessageStates.Sent, null), await State(ana));
        await app.Report(message, "delivered");
        Assert.Equal((MessageStates.Delivered, null), await State(ana));

        await app.Receive(Sam, "Could we do 3 pm?");
        await app.Tick();
        var notice = app.Twilio.Outbound.Last();
        Assert.Equal((Ana, Service), (notice.To, notice.From));
        await app.Receive(Ana, "3 pm works.");
        await app.Tick();
        var answer = app.Twilio.Outbound.Last();
        Assert.Equal((Sam, Service), (answer.To, answer.From));
        Assert.Equal("Ana Sample: 3 pm works.", answer.Body);
        // Each leg has a delivery of its own.
        await app.Report(answer, "undelivered", 30003);
        Assert.Equal((MessageStates.Failed, "unreachable"), await State(ana));
        Assert.Equal((MessageStates.Accepted, null), await State(ana, Ana));
        Assert.True((await ana.Thread(thread)).Thread.NeedsReview);
        var delivery = await ana.Do(service =>
            service.Delivery(ana.Last(Sam).GetAwaiter().GetResult().Id, default)
        );
        var attempt = Assert.Single(delivery.Attempts);
        Assert.Equal(["accepted", "undelivered"], attempt.Transitions.Select(item => item.Status));
        Assert.Equal(["request", "callback"], attempt.Transitions.Select(item => item.Source));
        Assert.Equal(30003, attempt.ErrorCode);
        Assert.DoesNotContain(Sam, delivery.MaskedDestination);
    }

    // ---- reports in every order ----

    [PlanningFact]
    public async Task AReportThatComesBeforeTheAnswerOfTheRequestCounts()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        // The status arrives while the request to send is still open.
        app.Twilio.BeforeAnswer = message => app.Report(message, "delivered");
        await app.Tick();
        Assert.Equal((MessageStates.Delivered, null), await State(ana));
        var message = Assert.Single(app.Twilio.Outbound);
        // Late and repeated reports change nothing.
        await app.Report(message, "sent");
        await app.Report(message, "queued");
        await app.Report(message, "delivered");
        await app.Report(message, "something_new");
        Assert.Equal((MessageStates.Delivered, null), await State(ana));
        await using var db = app.Db(ana.Id);
        Assert.Equal(
            ["accepted", "delivered", "queued", "sent"],
            await db.Transitions.Select(row => row.Status).Order().ToArrayAsync()
        );
    }

    [PlanningFact]
    public async Task TwoDifferentEndsAreAskedAboutAndNotGuessed()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        await app.Tick();
        var message = Assert.Single(app.Twilio.Outbound);
        await app.Report(message, "delivered");
        await app.Report(message, "undelivered", 30005);
        Assert.Equal((MessageStates.Delivered, null), await State(ana));
        await using var db = app.Db(ana.Id);
        Assert.True((await db.Attempts.AsNoTracking().SingleAsync()).Conflicted);
        // The provider's present word decides.
        await app.Tick();
        Assert.Equal((MessageStates.Failed, "unreachable"), await State(ana));
    }

    [PlanningFact]
    public async Task AReportCountsOnlyForItsOwnAttemptMessageAndAccount()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        await app.Tick();
        var message = Assert.Single(app.Twilio.Outbound);
        // A signed report about another message on the address of this attempt.
        var other = new FakeTwilio.Message
        {
            Sid = FakeTwilio.NewSid(),
            From = message.From,
            To = message.To,
            Body = message.Body,
            Callback = message.Callback,
            CreatedUtc = message.CreatedUtc,
        };
        Assert.False(await app.Report(other, "delivered"));
        Assert.Equal((MessageStates.Accepted, null), await State(ana));
        // An attempt that does not exist, for example of an account that was removed, is answered without work.
        var gone = new FakeTwilio.Message
        {
            Sid = message.Sid,
            From = message.From,
            To = message.To,
            Body = message.Body,
            Callback = "https://machine.example.test/api/sms/status/" + new string('a', 32),
            CreatedUtc = message.CreatedUtc,
        };
        Assert.False(await app.Report(gone, "delivered"));

        // The signature covers the address, so a report for one attempt is no report for another.
        var fields = MessageHarness.Status(message, "delivered");
        var moved = MessageHarness.Callback(SmsWebhook.StatusPrefix + new string('b', 32), fields);
        await Denied(app, service => service.Report(moved with { Reference = message.Reference }, default));
        var foreign = MessageHarness.Status(message, "delivered");
        foreign["AccountSid"] = "AC99999999999999999999999999999999";
        await Denied(app, service =>
            service.Report(
                MessageHarness.Callback(SmsWebhook.StatusPrefix + message.Reference, foreign) with
                {
                    Reference = message.Reference,
                },
                default
            )
        );
        Assert.Equal((MessageStates.Accepted, null), await State(ana));
    }

    private static Task Denied(MessageHarness app, Func<ISmsWebhookService, Task<bool>> act) =>
        MessageHarness.Refused("access_denied", 401, () => app.Machine(act));

    // ---- lost and refused requests ----

    [PlanningFact]
    public async Task ALostAnswerIsLookedUpAndNeverSentAgain()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        app.Twilio.Answers.Enqueue(app.Twilio.Lost(taken: true));
        await app.Tick();
        Assert.Equal((MessageStates.Unknown, "no_answer"), await State(ana));
        app.Twilio.Messages.Single(item => item.Direction == "outbound-api").Status = "delivered";
        await app.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal((MessageStates.Delivered, null), await State(ana));
        Assert.Single(app.Twilio.Outbound);
        Assert.Single(app.Twilio.Requests, request =>
            request.Method == "POST" && request.Path.EndsWith("Messages.json")
        );
    }

    [PlanningFact]
    public async Task AMessageThatNobodyFindsStaysUnknown()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, thread) = await Invited(app);
        app.Twilio.Answers.Enqueue(app.Twilio.Lost(taken: false));
        for (var step = 0; step < 14; step++)
        {
            await app.Pass(TimeSpan.FromHours(8));
        }
        Assert.Equal((MessageStates.Unknown, "no_answer"), await State(ana));
        Assert.Empty(app.Twilio.Outbound);
        await using var db = app.Db(ana.Id);
        Assert.Null((await db.Attempts.SingleAsync()).NextCheckUtc);
        Assert.NotNull((await ana.Thread(thread)).Thread);
    }

    [PlanningFact]
    public async Task TwoMessagesThatFitAreNeverTakenForOne()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        app.Twilio.Answers.Enqueue(message =>
        {
            // Another system of the same account sent the same words to the same phone.
            for (var copy = 0; copy < 2; copy++)
            {
                app.Twilio.Messages.Add(
                    new()
                    {
                        Sid = FakeTwilio.NewSid(),
                        From = message.From,
                        To = message.To,
                        Body = message.Body,
                        CreatedUtc = message.CreatedUtc,
                    }
                );
            }
            throw new TaskCanceledException();
        });
        await app.Tick();
        await app.Pass(TimeSpan.FromMinutes(2));
        Assert.Equal((MessageStates.Unknown, "no_answer"), await State(ana));
    }

    // The process ended after the request left and before its answer was saved.
    [PlanningFact]
    public async Task ACrashAfterTheRequestLeavesAnUnknownOutcomeThatACheckResolves()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        await app.Tick();
        var message = Assert.Single(app.Twilio.Outbound);
        await using (var db = app.Db(ana.Id))
        {
            await db.Attempts.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.Status, AttemptEntry.Created)
                    .SetProperty(row => row.ExternalId, (string?)null)
                    .SetProperty(row => row.NextCheckUtc, app.Clock.Now.AddMinutes(2))
            );
            await db.Dispatches.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.State, DispatchEntry.Sending)
            );
            await db.Messages.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.State, MessageStates.Pending)
            );
        }
        await using var restarted = app.Another();
        await restarted.Tick(maintain: true);
        Assert.Single(app.Twilio.Outbound);
        message.Status = "sent";
        await app.Pass(TimeSpan.FromMinutes(2));
        Assert.Equal((MessageStates.Sent, null), await State(ana));
        Assert.Single(app.Twilio.Outbound);
    }

    [PlanningFact]
    public async Task OnlyARequestThatWasCertainlyNotTakenIsRepeated()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        app.Twilio.Answers.Enqueue(FakeTwilio.Refused(429, 20429));
        app.Twilio.Answers.Enqueue(FakeTwilio.Refused(401, 20003));
        await app.Tick();
        Assert.Equal((MessageStates.Pending, "retrying"), await State(ana));
        // Not before the pause is over.
        await app.Pass(TimeSpan.FromSeconds(20));
        Assert.Single(app.Twilio.Answers);
        await app.Pass(TimeSpan.FromSeconds(10));
        Assert.Equal((MessageStates.Pending, "retrying"), await State(ana));
        app.Twilio.Unreachable = true;
        await app.Pass(TimeSpan.FromMinutes(2));
        Assert.Equal((MessageStates.Pending, "retrying"), await State(ana));
        app.Twilio.Unreachable = false;
        await app.Pass(TimeSpan.FromMinutes(8));
        Assert.Equal((MessageStates.Accepted, null), await State(ana));
        Assert.Single(app.Twilio.Outbound);
        await using var db = app.Db(ana.Id);
        Assert.Equal(4, await db.Attempts.CountAsync());
        Assert.Equal(4, await db.Attempts.Select(row => row.Reference).Distinct().CountAsync());
        // What was refused costs nothing.
        Assert.Equal(
            (await ana.Thread((await ana.Threads()).Items[0].Id)).Messages[0].EstimateMicros,
            await db
                .Usage.Where(row => row.Category == UsageEntry.Outbound || row.Category == UsageEntry.Carrier)
                .SumAsync(row => row.EstimatedMicros)
        );
    }

    [PlanningFact]
    public async Task ARequestIsNotRepeatedForEver()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, thread) = await Invited(app);
        for (var answer = 0; answer < 10; answer++)
        {
            app.Twilio.Answers.Enqueue(FakeTwilio.Refused(429, 20429));
        }
        for (var step = 0; step < 8; step++)
        {
            await app.Pass(TimeSpan.FromMinutes(31));
        }
        Assert.Equal((MessageStates.Failed, "provider_error"), await State(ana));
        Assert.Equal(5, app.Twilio.Answers.Count);
        Assert.True((await ana.Thread(thread)).Thread.NeedsReview);
    }

    [PlanningTheory]
    [InlineData(500, "")]
    [InlineData(502, "<html>Bad gateway</html>")]
    [InlineData(200, "not json")]
    [InlineData(201, "{}")]
    public async Task AnAnswerThatSaysNothingIsUnknown(int status, string body)
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        app.Twilio.Answers.Enqueue(FakeTwilio.Broken(status, body));
        await app.Tick();
        Assert.Equal((MessageStates.Unknown, "no_answer"), await State(ana));
        await app.Pass(TimeSpan.FromMinutes(30));
        Assert.Empty(app.Twilio.Outbound);
    }

    [PlanningFact]
    public async Task ThreeRefusalsHaveAReasonAndAnOptOutAtTheProviderIsKept()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, sam, thread) = await Invited(app);
        app.Twilio.Answers.Enqueue(FakeTwilio.Refused(400, 21610));
        await app.Tick();
        Assert.Equal((MessageStates.Suppressed, "opted_out"), await State(ana));
        Assert.True(Assert.Single((await ana.Status()).Participants).Suppressed);
        Assert.Equal("opted_out", (await ana.Thread(thread)).Problem);
        await MessageHarness.Refused("sms_opted_out", 409, () => ana.Agreed(sam));

        // The provider can also say it later, with the status.
        var ben = await ana.Friend("Ben Guest", Ben);
        await ana.Invite(await ana.Event("Walk", Tomorrow), ben);
        await app.Tick();
        await app.Report(app.Twilio.Outbound.Last(), "failed", 21610);
        Assert.Equal((MessageStates.Failed, "opted_out"), await State(ana, Ben));
        Assert.All((await ana.Status()).Participants, item => Assert.True(item.Suppressed));

        var lee = await ana.Friend("Lee Guest", "+15145550221");
        await ana.Invite(await ana.Event("Run", Tomorrow), lee);
        app.Twilio.Answers.Enqueue(FakeTwilio.Refused(400, 21614));
        await app.Tick();
        Assert.Equal((MessageStates.Failed, "not_a_mobile"), await State(ana, "+15145550221"));
        Assert.False((await ana.Status()).Participants.Single(item => item.Id == lee).Suppressed);
    }

    // ---- several workers ----

    [PlanningFact]
    public async Task TwoWorkersSendEachMessageOnce()
    {
        await using var app = await MessageHarness.StartLive(database);
        var ana = await app.LiveOwner(Ana);
        for (var number = 0; number < 6; number++)
        {
            var guest = await ana.Friend($"Guest {number}", $"+1514555022{number}");
            await ana.Invite(await ana.Event($"Lunch {number}", Tomorrow), guest);
        }
        await using var second = app.Another();
        await using var third = app.Another();
        await Task.WhenAll(app.Tick(), second.Tick(), third.Tick(), app.Tick(), second.Tick());
        Assert.Equal(6, app.Twilio.Outbound.Length);
        Assert.Equal(6, app.Twilio.Outbound.Select(message => message.To).Distinct().Count());
        await using var db = app.Db(ana.Id);
        Assert.Equal(6, await db.Attempts.CountAsync());
        Assert.All(await ana.Letters(), letter => Assert.Equal(MessageStates.Accepted, letter.State));
    }

    [PlanningFact]
    public async Task OneMessageDeliveredTwiceAtTheSameTimeCountsOnce()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, thread) = await Invited(app);
        await app.Tick();
        var sid = FakeTwilio.NewSid();
        await using var second = app.Another();
        await Task.WhenAll(
            app.Receive(Sam, "Which gate?", sid: sid),
            second.Receive(Sam, "Which gate?", sid: sid),
            app.Receive(Sam, "Which gate?", sid: sid)
        );
        await Task.WhenAll(app.Tick(), second.Tick());
        await app.Tick();
        Assert.Equal(1, (await ana.Thread(thread)).Messages.Count(item => item.Kind == MessageEntry.Answer));
        Assert.Single(app.Twilio.Outbound, message => message.To == Ana);
        await using var db = app.Db(ana.Id);
        Assert.Equal(1, await db.Receipts.CountAsync());
    }

    // ---- limits and costs ----

    // Two requests that count at the same time can both find no row. The one that comes second is not over the limit.
    [PlanningFact]
    public async Task CountingAtTheSameTimeRefusesOnlyWhatIsOverTheLimit()
    {
        await using var app = await MessageHarness.Start(database);
        const int Limit = 6;
        for (var round = 0; round < 40; round++)
        {
            var subject = $"subject {round}";
            var taken = await Task.WhenAll(
                Enumerable
                    .Range(0, Limit + 2)
                    .Select(_ =>
                        Task.Run(() =>
                            app.Machine<SmsLedger, bool>(ledger =>
                                ledger.Take(
                                    "test",
                                    subject,
                                    SmsLedger.Day,
                                    Limit,
                                    MessageHarness.Morning,
                                    default
                                )
                            )
                        )
                    )
            );
            Assert.Equal(Limit, taken.Count(allowed => allowed));
        }
    }

    [PlanningFact]
    public async Task TheBudgetHoldsMessagesAndNeverAnAnswerToAnOptOut()
    {
        await using var app = await MessageHarness.StartLive(database);
        var ana = await app.LiveOwner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var ben = await ana.Friend("Ben Guest", Ben);
        // The rent of the number, one code and what is left for less than one message.
        await using var db = app.Db();
        var spent = await db.Usage.SumAsync(row => row.EstimatedMicros);
        app.Settings[Variables.SmsBudget] = $"{(spent + 20_000) / 10_000}";
        await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.Tick();
        Assert.Equal((MessageStates.Pending, "budget"), await State(ana));
        Assert.Empty(app.Twilio.Outbound);
        Assert.True((await app.Admin(service => service.Overview(default))).Spending.Exhausted);

        await app.Receive(Ben, "ARRET");
        await app.Tick();
        Assert.Equal(Ben, Assert.Single(app.Twilio.Outbound).To);
        Assert.True((await ana.Status()).Participants.Single(item => item.Id == ben).Suppressed);

        app.Settings[Variables.SmsBudget] = "1000";
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Equal((MessageStates.Accepted, null), await State(ana));
    }

    [PlanningFact]
    public async Task ThePriceOfTheProviderTakesThePlaceOfTheEstimateOnce()
    {
        await using var app = await MessageHarness.StartLive(database);
        // Long enough for two segments.
        var (ana, _, _) = await Invited(app, "Please bring the form and be there ten minutes before");
        await app.Tick();
        var message = Assert.Single(app.Twilio.Outbound);
        await app.Report(message, "delivered");
        // The price comes minutes later and only with a look.
        message.Price = "-0.0075";
        await app.Pass(TimeSpan.FromMinutes(1));
        await app.Pass(TimeSpan.FromHours(1));
        await using var db = app.Db();
        var row = await db.Usage.SingleAsync(item => item.Category == UsageEntry.Outbound);
        Assert.Equal(
            (2, 16_600, 16_600, 7_500),
            (row.Units, row.EstimatedMicros, row.SettledMicros, row.ActualMicros)
        );
        // The provider's price is without the fee of the carrier, which stays an estimate.
        var carrier = await db.Usage.SingleAsync(item => item.Category == UsageEntry.Carrier);
        Assert.Equal((17_400, 0, 0), (carrier.EstimatedMicros, carrier.SettledMicros, carrier.ActualMicros));
        Assert.Equal(7_500, (await ana.Thread((await ana.Threads()).Items[0].Id)).Messages[0].PriceMicros);
        // The admin copies the fees of the month from the invoice.
        await app.Admin(service =>
            service.RecordCharge(new("2026-12", UsageEntry.Carrier, "USD", 25_000), default)
        );
        var spending = (await app.Admin(service => service.Overview(default))).Spending;
        Assert.Equal(7_500 + 25_000 + 1_150_000 + 58_300, spending.SpentMicros);
    }

    [PlanningFact]
    public async Task OneAccountAndOnePhoneGetNoMoreThanTheDailyLimits()
    {
        await using var app = await MessageHarness.StartLive(database);
        app.Settings[Variables.SmsRecipientDaily] = "2";
        app.Settings[Variables.SmsUserDaily] = "3";
        var ana = await app.LiveOwner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var ben = await ana.Friend("Ben Guest", Ben);
        for (var number = 0; number < 3; number++)
        {
            await ana.Invite(await ana.Event($"Lunch {number}", Tomorrow.AddDays(2)), sam);
        }
        await app.Tick();
        Assert.Equal(2, app.Twilio.Outbound.Length);
        await ana.Invite(await ana.Event("Walk", Tomorrow.AddDays(2)), ben);
        await ana.Invite(await ana.Event("Run", Tomorrow.AddDays(2)), ben);
        await app.Tick();
        Assert.Equal(3, app.Twilio.Outbound.Length);
        Assert.Equal((3, 3), ((await ana.Status()).SentToday, (await ana.Status()).DailyLimit));
        // A day of these limits starts at 00:00 UTC, which is still a decent hour in Canada.
        await app.Pass(TimeSpan.FromHours(8));
        Assert.Equal(3, app.Twilio.Outbound.Length);
        await app.Pass(TimeSpan.FromHours(2));
        Assert.Equal(5, app.Twilio.Outbound.Length);
    }

    // ---- switches ----

    [PlanningFact]
    public async Task EachPartOfLiveModeHasASwitchThatStartsOff()
    {
        await using var app = await MessageHarness.Start(database, SmsModes.Live);
        app.Settings[Variables.SmsVerifyService] = FakeTwilio.Verify;
        var ana = await app.LiveOwner(Ana);
        Assert.Equal(new(false, false, false, false, false), (await ana.Status()).Features);
        var sam = await ana.Friend("Sam Guest", Sam);
        var visit = await ana.Event("Lunch", Tomorrow);
        var draft = await ana.Draft(new(ConversationEntry.Event, visit, "Hello", sam));
        Assert.Equal("not_enabled", draft.Preview.Problem);
        app.Settings[Variables.SmsLiveParticipants] = "1";
        await ana.Send(draft.Id, draft.Preview.Approval);
        await app.Tick();
        Assert.Single(app.Twilio.Outbound);

        // The question reaches the owner. The answer waits as a draft, because replies are still off.
        await app.Receive(Sam, "Which gate?");
        await app.Tick();
        await app.Receive(Ana, "Gate 4");
        await app.Tick();
        var thread = await ana.Thread(draft.ThreadId);
        var answer = thread.Messages.Last();
        Assert.Equal(
            (MessageStates.Draft, "not_enabled", "Gate 4"),
            (answer.State, answer.Reason, answer.Text)
        );
        Assert.True(thread.Thread.NeedsReview);
        Assert.Equal(2, app.Twilio.Outbound.Length);
        // The person approves it later, after the admin turned replies on.
        app.Settings[Variables.SmsLiveReplies] = "1";
        var preview =
            await Assert.ThrowsAsync<Common.Infrastructure.ApiErrorHandling.Exception.ApiErrorException>(() =>
                ana.Send(answer.Id, "")
            );
        await ana.Send(answer.Id, (string)preview.Details!["approval"]!);
        await app.Tick();
        Assert.Contains("Gate 4", app.Twilio.Outbound.Last().Body);

        // Replies that do something have a switch too.
        await ana.Remind(ConversationEntry.Event, visit);
        app.Settings[Variables.SmsLiveReminders] = "1";
        await app.Pass(TimeSpan.FromHours(27));
        Assert.DoesNotContain("SNOOZE", (await ana.Last(Ana)).Text);
        Assert.StartsWith("DayByDay reminder:", app.Twilio.Outbound.Last().Body);
    }

    [PlanningFact]
    public async Task NoRequestLeavesInSimulationOrWhileTextMessagesAreOff()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner("+14165550110");
        var sam = await ana.Friend("Sam", "+15145550120");
        await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await ana.Remind(ConversationEntry.Event, await ana.Event("Walk", Tomorrow));
        await app.Settle();
        await app.Admin(service => service.Maintain(default));
        await ana.Answer((await ana.Threads()).Items[0].Id, "Hello");

        app.Settings[Variables.SmsMode] = SmsModes.Disabled;
        await app.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal((MessageStates.Cancelled, "mode_changed"), await State(ana, "+15145550120"));
        await MessageHarness.Refused("sms_disabled", 409, () => ana.Ask("+14165550110"));
        await MessageHarness.Refused("sms_simulation_only", 409, () => ana.Says("STOP"));
        await app.Pass(TimeSpan.FromDays(1));
        Assert.Empty(app.Twilio.Requests);

        // What simulation proved has no value in live mode.
        app.Settings[Variables.SmsMode] = SmsModes.Live;
        Assert.Null((await ana.Status()).Phone);
        Assert.Equal("no_number", (await ana.Status()).Problem);
    }

    [PlanningFact]
    public async Task TheSwitchOfTheAdminStopsEverythingButOptOuts()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        app.Settings[Variables.SmsStop] = "1";
        await app.Tick();
        Assert.Equal((MessageStates.Pending, "stopped"), await State(ana));
        await MessageHarness.Refused("sms_stopped", 409, () => ana.Ask(Ana));
        await app.Receive(Sam, "STOP", optOut: "STOP");
        await app.Tick();
        app.Settings[Variables.SmsStop] = "0";
        await app.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal((MessageStates.Suppressed, "opted_out"), await State(ana));
        Assert.Empty(app.Twilio.Outbound);
    }

    // A number that was not registered, or whose opt-out answers nobody checked, sends nothing.
    [PlanningFact]
    public async Task ANumberSendsOnlyWithItsRegistrationAndItsOptOutAnswers()
    {
        await using var app = await MessageHarness.StartLive(database);
        var ana = app.User();
        var line = await app.Admin(service =>
            service.CreateLine(
                new(LineEntry.Twilio, "New", Service, FakeTwilio.NewSid("PN"), FakeTwilio.Service),
                default
            )
        );
        await app.Assign(line, ana);
        await ana.Connect(Ana, FakeTwilio.PasscodeOfTheProvider);
        await ana.Invite(await ana.Event("Lunch", Tomorrow), await ana.Friend("Sam", Sam));
        await app.Tick();
        Assert.Equal((MessageStates.Pending, "number_not_ready"), await State(ana));
        await Change(1, LineEntry.PendingRegistration, true);
        await app.Pass(TimeSpan.FromMinutes(5));
        await Change(2, LineEntry.Approved, false);
        await app.Pass(TimeSpan.FromMinutes(5));
        Assert.Empty(app.Twilio.Outbound);
        await Change(3, LineEntry.Approved, true);
        await app.Pass(TimeSpan.FromMinutes(5));
        Assert.Single(app.Twilio.Outbound);

        Task Change(int version, string registration, bool optOuts) =>
            app.Admin(service =>
                service.UpdateLine(
                    line,
                    new(version, "New", LineEntry.Active, registration, "Synthetic evidence", optOuts),
                    default
                )
            );
    }

    // ---- messages whose webhook never came ----

    [PlanningFact]
    public async Task AnOptOutThatOnlyTheProviderKnowsIsFoundWithinTheHour()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        await app.Tick();
        await app.Pass(TimeSpan.FromHours(2));
        app.Twilio.Arrived(Sam, Service, "STOP");
        app.Twilio.Arrived("+15145550229", Service, "Who is this?");
        await app.Pass(TimeSpan.FromHours(1));
        // So is a text of somebody new, whose message nobody would have seen.
        var people = (await ana.Status()).Participants;
        Assert.Equal(
            [true, false],
            people.OrderByDescending(item => item.Name).Select(item => item.Suppressed)
        );
        // Found a second time, it is still one message.
        await app.Pass(TimeSpan.FromHours(1));
        await using var db = app.Db();
        Assert.Equal(2, await db.Receipts.IgnoreQueryFilters().CountAsync());
        var free = Assert.Single((await ana.Threads(new(Unread: true))).Items);
        Assert.Equal((1, "Who is this?"), (free.Unread, free.LastText));
    }

    [PlanningFact]
    public async Task ADayWithoutThatLookStopsEveryMessage()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, thread) = await Invited(app);
        await app.Tick();
        app.Twilio.Unreachable = true;
        await app.Pass(TimeSpan.FromHours(24));
        await ana.Answer(thread, "Are you coming?");
        app.Twilio.Unreachable = false;
        // The first tick looks at the list again, and only then the message goes.
        var before = app.Twilio.Outbound.Length;
        await app.Tick();
        Assert.Equal((MessageStates.Pending, "catching_up"), await State(ana));
        Assert.Equal(before, app.Twilio.Outbound.Length);
        await app.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal((MessageStates.Accepted, null), await State(ana));
    }

    // ---- what arrives ----

    [PlanningFact]
    public async Task AnAnswerOfTheProviderToAnOptOutIsNotRepeated()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        await app.Tick();
        await app.Receive(Sam, "Arr\u00eat", optOut: "STOP");
        await app.Tick();
        Assert.Single(app.Twilio.Outbound);
        Assert.True(Assert.Single((await ana.Status()).Participants).Suppressed);
        await app.Receive(Sam, "Commencer", optOut: "START");
        await app.Receive(Sam, "Aide", optOut: "HELP");
        await app.Tick();
        Assert.Single(app.Twilio.Outbound);
        Assert.False(Assert.Single((await ana.Status()).Participants).Suppressed);
        Assert.False(Assert.Single((await ana.Status()).Participants).Consented);
    }

    [PlanningFact]
    public async Task AMessageToNobodyKeepsNoText()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, _) = await Invited(app);
        await app.Tick();
        await app.TwilioLine("+16045550201");
        // From a service number, so an answer to it could go on for ever.
        await app.Receive("+16045550201", "STOP or reply YES");
        // To a number that nobody has.
        await app.Receive(Sam, "Hello?", to: "+16045550201");
        await app.Tick();
        await using var db = app.Db();
        var receipts = await db.Receipts.IgnoreQueryFilters().OrderBy(row => row.CreatedUtc).ToArrayAsync();
        Assert.Equal(["loop", "unassigned"], receipts.Select(row => row.Outcome));
        Assert.All(receipts, row => Assert.Null(row.Payload));
        Assert.All(receipts, row => Assert.Null(row.UserId));
        Assert.Empty(await ana.Reviews());
        Assert.Equal((1, 0), ((await ana.Threads()).Total, (await ana.Messages()).Unread));
        Assert.Single(app.Twilio.Outbound);

        // A number that is not of this installation, or that another service holds, is refused.
        await MessageHarness.Refused("access_denied", 401, () =>
            app.Receive(Sam, "Hello", to: "+16045550209")
        );
        await MessageHarness.Refused("access_denied", 401, () =>
            app.Receive(Sam, "Hello", service: "MG99999999999999999999999999999999")
        );
        await MessageHarness.Refused("access_denied", 401, () =>
            app.Receive(Sam, "Hello", change: fields => fields.Remove("MessagingServiceSid"))
        );
    }

    [PlanningFact]
    public async Task APictureIsNeitherOpenedNorPassedOnAndTheOwnerLearnsThatItCame()
    {
        await using var app = await MessageHarness.StartLive(database);
        var (ana, _, thread) = await Invited(app);
        await ana.Reads();
        await app.Tick();
        await app.Receive(Sam, "", change: fields =>
        {
            fields["NumMedia"] = "1";
            fields["MediaUrl0"] = "https://api.twilio.com/2010-04-01/Accounts/AC1/Messages/MM1/Media/ME1";
        });
        await app.Tick();
        Assert.Equal(["file"], await ana.Reasons());
        Assert.Equal("", (await ana.Thread(thread)).Messages.Single(item => item.Reason == "file").Text);
        var notice = app.Twilio.Outbound.Last();
        Assert.Equal(Ana, notice.To);
        Assert.Equal(
            "DayByDay: Sam Guest wrote about Tue, Dec 29, 2:00 pm. Reply with your answer, or open DayByDay."
                + " Reply STOP to opt out.",
            notice.Body
        );
        Assert.DoesNotContain(app.Twilio.Requests, request => request.Path.Contains("Media"));
        // One of the owner does nothing, also when it has words. OpenAI sees neither of them.
        await app.Receive(Ana, "This is the gate", change: fields => fields["NumMedia"] = "1");
        await app.Tick();
        Assert.Equal("file", Assert.Single(await ana.Reviews()).Reason);
        Assert.Single(app.Twilio.Outbound, message => message.To == Sam);
        Assert.Empty(app.OpenAi.Prompts);
    }
}
