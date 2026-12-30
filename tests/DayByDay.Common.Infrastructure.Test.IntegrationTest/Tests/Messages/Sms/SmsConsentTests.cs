using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// Who holds a phone, who agreed to what, and what happens when they change their mind.
[Collection("planning")]
public sealed class SmsConsentTests(PlanningDatabase database)
{
    private const string Ana = "+14165550110";
    private const string Ben = "+14165550111";
    private const string Sam = "+15145550120";
    private const string Event = ConversationEntry.Event;
    private static readonly DateTimeOffset Tomorrow = MessageHarness.Morning.AddHours(28);

    // ---- the one-time code ----

    [PlanningFact]
    public async Task ACodeProvesOnePhoneForOneAccountAndOnce()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        await MessageHarness.Refused("sms_number_required", 409, () => ana.Ask(Ana));
        await app.Assign(await app.SimulatedLine(), ana);
        await MessageHarness.Refused("sms_notice_changed", 409, () =>
            ana.Phone(service => service.StartVerification(new(Ana, true, "2020-01-01"), default))
        );
        await MessageHarness.Refused("invalid_message", 422, () =>
            ana.Phone(service => service.StartVerification(new(Ana, false, SmsNotice.Version), default))
        );

        var first = await ana.Ask(Ana);
        Assert.False(await ana.Prove(first, "111111"));
        await MessageHarness.Refused("invalid_message", 422, () => ana.Prove(first, "abc"));
        // A second request takes the place of the first one, whose code proves nothing any more.
        app.Clock.Advance(TimeSpan.FromSeconds(5));
        var second = await ana.Ask("+14165550119");
        await MessageHarness.Refused("sms_verification_ended", 409, () => ana.Prove(first));
        Assert.True(await ana.Prove(second));
        await MessageHarness.Refused("sms_verification_ended", 409, () => ana.Prove(second));
        Assert.EndsWith("0119", (await ana.Status()).Phone!.MaskedNumber);
        Assert.Null((await ana.Status()).Verification);
    }

    [PlanningFact]
    public async Task ACodeEndsAfterTenMinutesAndAfterFiveWrongTries()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = app.User();
        await app.Assign(await app.SimulatedLine(), ana);
        var late = await ana.Ask(Ana);
        app.Clock.Advance(TimeSpan.FromMinutes(10));
        await MessageHarness.Refused("sms_verification_ended", 409, () => ana.Prove(late));

        var guessed = await ana.Ask(Ana);
        for (var attempt = 1; attempt < 5; attempt++)
        {
            Assert.False(await ana.Prove(guessed, $"00000{attempt}"));
            Assert.Equal(5 - attempt, (await ana.Status()).Verification!.ChecksLeft);
        }
        await MessageHarness.Refused("sms_verification_ended", 409, () => ana.Prove(guessed, "000005"));
        await MessageHarness.Refused("sms_verification_ended", 409, () => ana.Prove(guessed));
        Assert.Null((await ana.Status()).Phone);
    }

    [PlanningFact]
    public async Task CodesAreLimitedByAccountPhoneAddressAndInstallation()
    {
        await using var app = await MessageHarness.Start(database);
        async Task<MessageOwner> Somebody()
        {
            var user = app.User();
            await app.Assign(await app.SimulatedLine(), user);
            return user;
        }

        // One minute between two messages of one request, and three at most.
        var ana = await Somebody();
        var request = await ana.Ask(Ana);
        await Limited(() => ana.Phone(service => service.ResendVerification(request, default)));
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await ana.Phone(service => service.ResendVerification(request, default));
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await ana.Phone(service => service.ResendVerification(request, default));
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await MessageHarness.Refused("sms_verification_ended", 409, () =>
            ana.Phone(service => service.ResendVerification(request, default))
        );
        // Five a day for one account, also over several requests.
        await ana.Ask(Ana);
        await ana.Ask("+14165550119");
        await Limited(() => ana.Ask("+14165550118"));

        // Five a day for one phone, whoever asks. The phone got four already.
        app.Caller.Address = "192.0.2.11";
        var ben = await Somebody();
        await ben.Ask(Ana);
        await Limited(() => ben.Ask(Ana));

        // Ten an hour from one address.
        app.Caller.Address = "192.0.2.12";
        for (var count = 0; count < 10; count++)
        {
            await (await Somebody()).Ask($"+16045550{120 + count}");
        }
        var eleventh = await Somebody();
        await Limited(() => eleventh.Ask("+16045550140"));
        app.Caller.Address = "192.0.2.13";
        await eleventh.Ask("+16045550140");

        // The admin's limit for the whole installation.
        app.Settings[Variables.SmsVerifyDaily] = "17";
        await Limited(async () => await (await Somebody()).Ask("+16045550141"));

        static async Task Limited(Func<Task> act)
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(act);
            Assert.Equal(("sms_limit", 429), (error.Message, error.Status));
            Assert.InRange((int)error.Details!["retryAfterSeconds"]!, 1, 86_400);
        }
    }

    [PlanningFact]
    public async Task AnotherPhoneNeedsARecentSignInAndEndsEverythingOfTheOldOne()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.Settle();
        app.Settings[Variables.SmsStop] = "1";
        await ana.Says("Which gate?", sam);
        app.Settings[Variables.SmsStop] = "0";

        const string other = "+14165550119";
        await MessageHarness.Refused("sms_sign_in_again", 403, () => ana.Ask(other));
        app.Caller.SignedInUtc = app.Clock.Now.AddMinutes(-11);
        await MessageHarness.Refused("sms_sign_in_again", 403, () => ana.Ask(other));
        app.Caller.SignedInUtc = null;
        // The same phone can always be proved again and keeps its choices.
        Assert.True(await ana.Prove(await ana.Ask(Ana)));
        Assert.True((await ana.Status()).Phone!.Reminders);

        app.Caller.SignedInUtc = app.Clock.Now;
        Assert.True(await ana.Prove(await ana.Ask(other)));
        var phone = (await ana.Status()).Phone!;
        Assert.EndsWith("0119", phone.MaskedNumber);
        Assert.False(phone.Reminders || phone.Commands || phone.Forwarding || phone.Previews);
        // What was agreed on the old phone ended with it, and the records say so.
        await using var db = app.Db(ana.Id);
        var chosen = await db
            .Consents.Where(row => row.ParticipantId == null && row.Purpose != SmsPurposes.Verification)
            .ToArrayAsync();
        Assert.Single(chosen.Select(row => row.Recipient).Distinct());
        Assert.Equal((4, 4), (chosen.Count(row => row.Granted), chosen.Count(row => !row.Granted)));
        // The notice that still waited for the old phone is gone, and the new one was told nothing that it could answer.
        Assert.Equal((MessageStates.Cancelled, "phone_changed"), State(await ana.Last(Ana)));
        await ana.Choose(settings => settings);
        await ana.Says("Gate 4");
        Assert.Equal("nothing_waits", Assert.Single(await ana.Reviews()).Reason);
        Assert.Single(await ana.Letters(), letter => letter.To == Sam);

        // Disconnecting first is no way around the sign-in.
        await ana.Phone(service => service.Disconnect(default));
        app.Caller.SignedInUtc = null;
        await MessageHarness.Refused("sms_sign_in_again", 403, () => ana.Ask(Ana));
        Assert.True(await ana.Prove(await ana.Ask(other)));

        // A phone is of the person or of a participant, never of both.
        app.Caller.SignedInUtc = app.Clock.Now;
        await MessageHarness.Refused("message_participant_exists", 409, () => ana.Ask(Sam));
    }

    private static (string, string?) State(MessageHarness.Letter letter) => (letter.State, letter.Reason);

    [PlanningFact]
    public async Task APhoneOfAnotherModeIsStillShownAndCanBeTakenAway()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        Assert.Null((await ana.Status()).EarlierPhone);

        app.Settings[Variables.SmsMode] = SmsModes.Disabled;
        var status = await ana.Status();
        Assert.Null(status.Phone);
        Assert.Equal("+1 ••• ••• " + Ana[^4..], status.EarlierPhone);
        Assert.Equal("disabled", status.Problem);

        Assert.True(await ana.Phone(service => service.Disconnect(default)));
        Assert.Null((await ana.Status()).EarlierPhone);
    }

    // ---- the consent of a participant ----

    [PlanningFact]
    public async Task ConsentIsWrittenForOneNumberAndOnePurposeWithItsEvidence()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Guest("Sam Guest", Sam);
        await MessageHarness.Refused("invalid_message", 422, () =>
            ana.Phone(service =>
                service.RecordConsent(
                    sam,
                    new(true, ConsentEntry.Email, app.Clock.Now, " ", SmsNotice.Version),
                    default
                )
            )
        );
        // A phone call leaves nothing in writing.
        foreach (var method in new[] { ConsentEntry.Spoken, "call" })
        {
            await MessageHarness.Refused("invalid_message", 422, () =>
                ana.Phone(service =>
                    service.RecordConsent(
                        sam,
                        new(true, method, app.Clock.Now, "By phone", SmsNotice.Version),
                        default
                    )
                )
            );
        }
        await MessageHarness.Refused("invalid_message", 422, () =>
            ana.Agreed(sam, at: app.Clock.Now.AddDays(1))
        );
        await ana.Agreed(sam, at: app.Clock.Now.AddDays(-3));
        var consent = Assert.Single(await ana.Phone(service => service.Consents(sam, default)));
        Assert.Equal(
            (SmsPurposes.Appointments, true, "Synthetic email of today", SmsNotice.Version),
            (consent.Purpose, consent.Granted, consent.Evidence, consent.NoticeVersion)
        );
        Assert.InRange((consent.RecordedUtc - consent.ObtainedUtc).TotalDays, 3, 3.001);
        Assert.True(Assert.Single((await ana.Status()).Participants).Consented);

        // Another number of the installation is another sender, which nobody agreed to.
        await using var db = app.Db();
        var line = (
            await db.Assignments.IgnoreQueryFilters().SingleAsync(row => row.UserId == ana.Id)
        ).LineId;
        await app.Admin(service => service.EndAssignment(line, default));
        await app.Assign(await app.SimulatedLine("Second"), ana);
        Assert.False(Assert.Single((await ana.Status()).Participants).Consented);
        // Another phone of the same person is one too.
        await ana.Agreed(sam);
        var guest = Assert.Single((await ana.Status()).Participants);
        Assert.True(guest.Consented);
        await ana.Do(service =>
            service.UpdateParticipant(sam, new(guest.Version, "Sam Guest", "en", "+15145550129"), default)
        );
        Assert.False(Assert.Single((await ana.Status()).Participants).Consented);
    }

    [PlanningFact]
    public async Task AWithdrawalThatTheOwnerRecordsEndsWhatStillWaits()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        var sent = await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        // Someone who says it aloud is heard as well, and nobody has to write where a record is.
        await ana.Phone(service =>
            service.RecordConsent(
                sam,
                new(false, ConsentEntry.Spoken, app.Clock.Now, "", SmsNotice.Version),
                default
            )
        );
        await app.Settle();
        Assert.Equal((MessageStates.Suppressed, "no_consent"), State(await ana.Last(Sam)));
        Assert.Equal("declined", (await ana.Thread(sent.ThreadId)).Problem);

        // Without the withdrawal in the queue, the last look before the send finds it.
        await ana.Agreed(sam);
        await ana.Answer(sent.ThreadId, "Is it all right now?");
        await using var db = app.Db(ana.Id);
        var latest = await db.Consents.OrderByDescending(row => row.RecordedUtc).FirstAsync();
        db.Consents.Add(
            new()
            {
                Id = Guid.NewGuid(),
                UserId = ana.Id,
                ParticipantId = sam,
                Recipient = latest.Recipient,
                LineId = latest.LineId,
                Generation = latest.Generation,
                Purpose = latest.Purpose,
                Granted = false,
                Method = ConsentEntry.Web,
                Notice = SmsNotice.Version,
                ObtainedUtc = app.Clock.Now,
                RecordedUtc = app.Clock.Now,
            }
        );
        await db.SaveChangesAsync();
        await app.Settle();
        Assert.Equal((MessageStates.Suppressed, "no_consent"), State(await ana.Last(Sam)));
    }

    // Titles, names and replies that do something are choices of their own. A text that waits was written while they were on,
    // so it is written again and the phone never shows what the person no longer wants on it.
    [PlanningFact]
    public async Task WhatStillWaitsForTheOwnersPhoneFollowsEveryChoice()
    {
        const string OptOut = " Reply STOP to opt out.";
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.Settle();

        // Eleven at night in Toronto, so the question waits until the quiet hours end.
        await app.Pass(TimeSpan.FromHours(13));
        await ana.Says("Could we do 3 pm?", sam);
        await app.Settle();
        var waiting = await ana.Last(Ana);
        Assert.Equal((MessageStates.Pending, "quiet_hours"), State(waiting));
        Assert.Contains("Sam Guest wrote about Tue, Dec 29, 2:00 pm: \"Could we do 3 pm?\"", waiting.Text);

        // Without titles and names. It is the same message, also when a worker had just taken it.
        await using var db = app.Db(ana.Id);
        await db
            .Dispatches.Where(row => row.Id == waiting.Id)
            .ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.State, DispatchEntry.Claimed)
                    .SetProperty(row => row.ClaimId, Guid.NewGuid())
                    .SetProperty(row => row.ClaimedUntilUtc, app.Clock.Now.AddDays(1))
            );
        await ana.Choose(settings => settings with { Previews = false });
        var discreet = await ana.Last(Ana);
        Assert.Equal(waiting.Id, discreet.Id);
        Assert.Equal(
            "DayByDay: a participant wrote about Tue, Dec 29, 2:00 pm."
                + $" Reply with your answer, or open DayByDay.{OptOut}",
            discreet.Text
        );
        // Without replies that do something the text does not offer one.
        await ana.Choose(settings => settings with { Previews = false, Commands = false });
        await app.Pass(TimeSpan.FromHours(9));
        await app.Settle();
        var letter = await ana.Last(Ana);
        Assert.Equal((waiting.Id, MessageStates.Delivered), (letter.Id, letter.State));
        Assert.Equal(
            $"DayByDay: a participant wrote about Tue, Dec 29, 2:00 pm. Open DayByDay to answer.{OptOut}",
            letter.Text
        );

        // A reminder that waits for the budget, and the last look before the send when only the record says no.
        await ana.Choose(settings => settings);
        app.Settings[Variables.SmsBudget] = "1";
        await ana.Remind(Event, await ana.Event("Dentist", app.Clock.Now.AddHours(2)), lead: 90);
        await app.Pass(TimeSpan.FromMinutes(40));
        Assert.Contains("DayByDay reminder: Dentist - ", (await ana.Last(Ana)).Text);
        await ana.Choose(settings => settings with { Previews = false });
        var reminder = (await ana.Last(Ana));
        Assert.StartsWith("DayByDay reminder: an event on Tue, Dec 29, ", reminder.Text);
        Assert.Equal((MessageStates.Pending, "budget"), (reminder.State, reminder.Reason));
        await ana.Choose(settings => settings);
        Assert.Contains("DayByDay reminder: Dentist - ", (await ana.Last(Ana)).Text);
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var latest = await db
            .Consents.Where(row => row.Purpose == SmsPurposes.Previews)
            .OrderByDescending(row => row.RecordedUtc)
            .FirstAsync();
        db.Consents.Add(
            new()
            {
                Id = Guid.NewGuid(),
                UserId = ana.Id,
                Recipient = latest.Recipient,
                LineId = latest.LineId,
                Generation = latest.Generation,
                Purpose = latest.Purpose,
                Granted = false,
                Method = ConsentEntry.Web,
                Notice = SmsNotice.Version,
                ObtainedUtc = app.Clock.Now,
                RecordedUtc = app.Clock.Now,
            }
        );
        await db.SaveChangesAsync();
        app.Settings[Variables.SmsBudget] = "1000";
        await app.Pass(TimeSpan.FromHours(1));
        Assert.Equal((MessageStates.Suppressed, "no_consent"), State(await ana.Last(Ana)));
    }

    // ---- STOP, START and HELP ----

    [PlanningFact]
    public async Task StopEndsEverythingForThatPhoneOnEveryNumberOfTheService()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var ben = await app.Owner(Ben);
        var hers = await ana.Friend("Sam", Sam);
        var his = await ben.Friend("Samuel", Sam);
        await ana.Invite(await ana.Event("Lunch", Tomorrow), hers);
        await app.Settle();
        var waiting = await ben.Invite(await ben.Event("Training", Tomorrow), his);

        await ana.Says("Stop.", hers);
        await app.Settle();
        // Ben's message was approved and queued before, and it is still not sent.
        Assert.Equal((MessageStates.Suppressed, "opted_out"), State(await ben.Last(Sam)));
        Assert.Equal("opted_out", (await ben.Thread(waiting.ThreadId)).Problem);
        Assert.True(Assert.Single((await ana.Status()).Participants).Suppressed);
        Assert.True(Assert.Single((await ben.Status()).Participants).Suppressed);
        // The provider confirms STOP itself, so DayByDay does not write a second time.
        Assert.Single(await ana.Letters());
        Assert.Equal("opt_out", Assert.Single(await ana.Reviews()).Reason);
        // They can still write, and nothing is sent back.
        await ana.Says("Sorry, wrong button", hers);
        Assert.Equal("Sorry, wrong button", Assert.Single((await ana.Threads()).Items).LastText);
        Assert.Single(await ana.Letters(), letter => letter.To == Sam);

        // Nobody can agree for them, not even with an older email.
        await MessageHarness.Refused("sms_opted_out", 409, () => ana.Agreed(hers));
        await ana.Says("START", hers);
        await app.Settle();
        Assert.Single(await ana.Letters(), letter => letter.To == Sam);
        Assert.Equal((MessageStates.Suppressed, "opted_out"), State(await ben.Last(Sam)));
        Assert.False(Assert.Single((await ana.Status()).Participants).Consented);
        await MessageHarness.Refused("invalid_message", 422, () =>
            ana.Agreed(hers, at: MessageHarness.Morning)
        );
        await ana.Agreed(hers);
        Assert.True(Assert.Single((await ana.Status()).Participants).Consented);
        Assert.False(Assert.Single((await ben.Status()).Participants).Consented);
        await ana.Invite(await ana.Event("Another lunch", Tomorrow.AddDays(1)), hers);
        await app.Settle();
        Assert.Equal(MessageStates.Delivered, (await ana.Last(Sam)).State);
    }

    [PlanningFact]
    public async Task AWithdrawalInOtherWordsOrInFrenchIsHonouredAndAnsweredOnce()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var luc = await ana.Friend("Luc", Sam, "fr");
        await ana.Invite(await ana.Event("Lunch", Tomorrow), luc);
        await app.Settle();
        Assert.Contains("CONFIRMER", (await ana.Last(Sam)).Text);
        // An answer can hold a clear withdrawal. It is not forwarded as an answer.
        await ana.Says("Arr\u00eatez de m\u2019\u00e9crire svp", luc);
        await app.Settle();
        var goodbye = (await ana.Last(Sam));
        Assert.Equal("Ana Sample: Vous ne recevrez plus de messages. C'est confirm\u00e9.", goodbye.Text);
        Assert.Equal((MessageEntry.OptOut, MessageStates.Delivered), (goodbye.Kind, goodbye.State));
        await ana.Says("ARR\u00caT", luc);
        await app.Settle();
        Assert.Equal(2, (await ana.Letters()).Count(letter => letter.To == Sam));
        Assert.DoesNotContain(await ana.Letters(), letter => letter.To == Ana);
        await using var db = app.Db();
        Assert.Equal(SuppressionEntry.Withdrawal, (await db.Suppressions.SingleAsync()).Reason);

        // An owner who writes such words to a guest withdraws nothing.
        var mia = await ana.Friend("Mia", "+15145550121");
        await ana.Invite(await ana.Event("Walk", Tomorrow), mia);
        await app.Settle();
        await ana.Says("Can I call you at night?", mia);
        await ana.Says("Please do not text me at night");
        Assert.Contains("do not text me at night", (await ana.Last("+15145550121")).Text);
        Assert.False((await ana.Status()).Phone!.Suppressed);
        // While nobody waits for an answer they can only mean DayByDay.
        await ana.Says("Please stop texting me");
        Assert.True((await ana.Status()).Phone!.Suppressed);
    }

    // The known words are for the service number, also while a person waits for an answer.
    [PlanningFact]
    public async Task TheOwnersStopIsNeverPassedOn()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Reads();
        var sam = await ana.Friend("Sam", Sam);
        await ana.Invite(await ana.Event("Walk", Tomorrow), sam);
        await app.Settle();
        await ana.Says("Shall I wait or stop?", sam);
        await ana.Says("HELP");
        await ana.Says("Stop");
        Assert.True((await ana.Status()).Phone!.Suppressed);
        Assert.Single(await ana.Letters(), letter => letter.To == Sam);
        // OpenAI read the question of the guest and neither of the two words.
        Assert.Contains("Shall I wait or stop?", Assert.Single(app.OpenAi.Prompts).Input);
    }

    [PlanningFact]
    public async Task TheOwnersOwnStopTurnsEveryChoiceOffAlsoWhilePaused()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Choose(settings => settings with { Paused = true });
        await ana.Says("STOP");
        var phone = (await ana.Status()).Phone!;
        Assert.True(phone.Suppressed);
        Assert.False(phone.Reminders || phone.Commands || phone.Forwarding || phone.Previews);
        await MessageHarness.Refused("sms_opted_out", 409, () => ana.Choose(settings => settings));
        await ana.Says("START");
        // START alone brings nothing back.
        Assert.False((await ana.Status()).Phone!.Suppressed);
        Assert.False((await ana.Status()).Phone!.Reminders);
        await ana.Choose(settings => settings);
        Assert.True((await ana.Status()).Phone!.Reminders);
    }

    [PlanningFact]
    public async Task HelpSaysWhoWritesAndHowToStopAtMostOnceAnHour()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var luc = await ana.Friend("Luc", Sam, "fr");
        await ana.Says("AIDE", luc);
        await ana.Says("aide", luc);
        await app.Settle();
        var letter = Assert.Single(await ana.Letters());
        Assert.Equal(
            "Ce num\u00e9ro envoie des messages de Ana Sample. ARRET pour ne plus en recevoir.",
            letter.Text
        );
        Assert.Equal(MessageStates.Delivered, letter.State);
        app.Clock.Advance(TimeSpan.FromHours(1));
        await ana.Says("AIDE", luc);
        Assert.Equal(2, (await ana.Letters()).Length);
        // The provider answers the English word itself.
        await ana.Says("HELP", luc);
        Assert.Equal(2, (await ana.Letters()).Length);
    }

    // Neither a yes nor a no in passing confirms or cancels an appointment. CANCEL alone is a way to opt out.
    [PlanningFact]
    public async Task YesAndCancelNeverTouchAnAppointment()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam", Sam);
        var visit = await ana.Event("Lunch", Tomorrow);
        var sent = await ana.Invite(visit, sam);
        await app.Settle();
        var before = await ana.Event(visit);
        await ana.Says("YES", sam);
        Assert.Null((await ana.Thread(sent.ThreadId)).Thread.ConfirmedUtc);
        await ana.Says("CANCEL", sam);
        Assert.Equal(before, await ana.Event(visit));
        Assert.True(Assert.Single((await ana.Status()).Participants).Suppressed);
    }

    [PlanningFact]
    public async Task ARemovedParticipantGetsNothingMore()
    {
        await using var app = await MessageHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam", Sam);
        var sent = await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await ana.Do(service => service.RemoveParticipant(sam, default));
        await app.Settle();
        Assert.Equal((MessageStates.Cancelled, "participant_removed"), State(await ana.Last(Sam)));
        Assert.Equal("closed", (await ana.Thread(sent.ThreadId)).Problem);
        Assert.Empty((await ana.Status()).Participants);
        // Adding the person again brings no consent back.
        await ana.Guest("Sam", Sam);
        Assert.False(Assert.Single((await ana.Status()).Participants).Consented);
    }
}
