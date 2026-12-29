using System.Text.Json;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Sms;

// Texting any number on the responsibility of the user, without registering a person first: what is recorded, what the
// person reads, and what still keeps a message back.
[Collection("planning")]
public sealed class SmsResponsibilityTests(PlanningDatabase database)
{
    private const string Ana = "+14165550110";
    private const string Ben = "+14165550111";
    private const string Sam = "+15145550120";
    private const string Lee = "+15145550121";
    private const string Ending = " Reply STOP to opt out.";

    // An account that already took the responsibility.
    private static async Task<SmsOwner> Writer(SmsHarness app, string phone)
    {
        var owner = await app.Owner(phone);
        await owner.Answers();
        return owner;
    }

    // A task without a date, such as a job application.
    private static Task<string> Job(SmsOwner ana, string title) => ana.Todo(title, due: null);

    // Writes about it and approves the message.
    private static async Task<SmsSendResultDto> Write(SmsOwner ana, string task, Guid guest, string text)
    {
        var draft = await Draft(ana, task, guest, text);
        return await ana.Do(service => service.SendDraft(draft.Id, new(draft.Preview.Approval), default));
    }

    private static Task<SmsDraftResultDto> Draft(
        SmsOwner ana,
        string task,
        Guid guest,
        string text,
        bool title = false
    ) =>
        ana.Do(service =>
            service.CreateDraft(new(ConversationEntry.Task, task, text, guest, IncludeTitle: title), default)
        );

    private static async Task<bool> Responsible(SmsOwner ana, Guid guest) =>
        (await ana.Person(guest)).Responsible;

    [PlanningFact]
    public async Task ItIsTakenOnceForEveryoneAndTheRecordSaysWhenAndForWhichWords()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        Assert.True((await ana.Status()).Features.Responsibility);
        var sam = await ana.Stranger(Sam);
        var task = await Job(ana, "Apply at Example");
        var before = (await Draft(ana, task, sam, "Hello")).Preview;
        Assert.Equal("no_consent", before.Problem);

        // An earlier version of the words is not enough, and nothing is saved.
        await SmsHarness.Refused("sms_notice_changed", 409, () =>
            ana.Choose(settings => settings with { Responsibility = true, NoticeVersion = "2020-01-01" })
        );
        Assert.Null((await ana.Status()).Phone!.ResponsibleSinceUtc);

        await ana.Answers();
        var since = (await ana.Status()).Phone!.ResponsibleSinceUtc!.Value;
        Assert.InRange((app.Clock.Now - since).TotalSeconds, 0, 1);
        // It holds for a number that is typed later too, and never looks like a consent of the person.
        foreach (var guest in new[] { sam, await ana.Stranger(Lee) })
        {
            var person = await ana.Person(guest);
            Assert.Equal(
                (false, true, false, false),
                (person.Consented, person.Responsible, person.Declined, person.Suppressed)
            );
            Assert.Null(person.Consent);
            Assert.Empty(await ana.Do(service => service.Consents(guest, default)));
        }
        // The user read the same words before they took it.
        var after = (await Draft(ana, task, sam, "Hello")).Preview;
        Assert.Null(after.Problem);
        Assert.Equal("Ana Sample: Hello." + Ending, after.Text);
        Assert.Equal(before.Text, after.Text);

        // One record of the user, for the number that writes. Saving other settings adds none.
        await ana.Choose(settings => settings with { LeadMinutes = 45 });
        await using var db = app.Db(ana.Id);
        var taken = await db
            .Consents.AsNoTracking()
            .SingleAsync(row => row.Purpose == SmsPurposes.Responsibility);
        Assert.Equal(
            (ana.Id, true, ConsentEntry.Web, SmsNotice.Version, since),
            (taken.UserId, taken.Granted, taken.Method, taken.Notice, taken.RecordedUtc)
        );
        Assert.Null(taken.ParticipantId);
        Assert.NotNull(taken.LineId);
        // The history of the settings shows it as well.
        var changes = new List<ActivityChangeDto>();
        foreach (
            var item in (await app.Activity(ana.Id)).Items.Where(item => item.Action == "sms_settings_update")
        )
        {
            var entry = await app.As<IActivityService, ActivityPageDto>(ana.Id, service =>
                service.List(0, 1, null, null, null, item.Id, default, includeChanges: true)
            );
            changes.AddRange(Assert.Single(entry.Items).Changes!);
        }
        Assert.Contains(new("Responsibility for people who did not agree", "Off", "On"), changes);

        // Taking it back is a record as well, and what still waits is not sent.
        await Write(ana, task, sam, "Is the position open?");
        await ana.Choose(settings => settings with { Responsibility = false });
        await app.Settle();
        var letter = (await ana.Last(Sam));
        Assert.Equal((SmsStates.Suppressed, "no_consent"), (letter.State, letter.Reason));
        Assert.False(await Responsible(ana, sam));
        var records = await db
            .Consents.Where(row => row.Purpose == SmsPurposes.Responsibility)
            .OrderBy(row => row.RecordedUtc)
            .Select(row => row.Granted)
            .ToArrayAsync();
        Assert.Equal([true, false], records);
    }

    // The same number is the same person, however it is written. The name is for the user and can come later.
    [PlanningFact]
    public async Task ANumberIsEnoughToTextSomeone()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await Writer(app, Ana);
        var sam = await ana.Stranger("(514) 555-0120");
        Assert.Equal(sam, await ana.Stranger(Sam));
        var person = Assert.Single((await ana.Status()).Participants);
        Assert.Equal(
            ("", "+1 \u2022\u2022\u2022 \u2022\u2022\u2022 0120"),
            (person.Name, person.MaskedNumber)
        );

        var sent = await Write(ana, await Job(ana, "Apply at Example"), sam, "Is the position open?");
        await app.Settle();
        // The user has to know who it is, so their pages say the whole number. An assistant and the notice on the phone get
        // the end of it.
        Assert.Equal(("+1 514-555-0120", "+1 514-555-0120"), await Shown(null));
        Assert.Equal((person.MaskedNumber, null), await Shown("Sample assistant"));
        await ana.Says("Yes, who are you?", sam);
        Assert.StartsWith(
            "DayByDay: the number ending in 0120 wrote: \"Yes, who are you?\"",
            (await ana.Last(Ana)).Text
        );
        Assert.Equal(1, (await ana.Threads(new(Search: "0120"))).Total);
        Assert.Equal(0, (await ana.Threads(new(Search: "0121"))).Total);

        // A name that was missing is filled in. One that the user already gave stays.
        Assert.Equal(sam, await ana.Guest("Sam Recruiter", "514 555 0120"));
        Assert.Equal(sam, await ana.Guest("Somebody", Sam, "fr"));
        person = Assert.Single((await ana.Status()).Participants);
        Assert.Equal(("Sam Recruiter", "en"), (person.Name, person.Language));
        Assert.Equal("Sam Recruiter", (await ana.Thread(sent.ThreadId)).Thread.Participant);
        await ana.Do(service => service.UpdateParticipant(sam, new(person.Version, "", "en"), default));
        Assert.Equal("", (await ana.Person(sam)).Name);

        // Only a Canadian phone of somebody else.
        foreach (var number in new[] { "+12125550120", "+18005550120", "12345", "" })
        {
            await SmsHarness.Refused("sms_number_invalid", 422, () => ana.Stranger(number));
        }
        await SmsHarness.Refused("sms_own_number", 409, () => ana.Stranger(Ana));
        Assert.Single((await ana.Status()).Participants);

        // Two people never share a number, also when one of them is edited.
        var lee = await ana.Stranger(Lee);
        foreach (var (number, code) in new[] { (Sam, "sms_participant_exists"), (Ana, "sms_own_number") })
        {
            await SmsHarness.Refused(code, 409, () =>
                ana.Do(service => service.UpdateParticipant(lee, new(1, null, "en", number), default))
            );
        }
        Assert.EndsWith("0121", (await ana.Person(lee)).MaskedNumber);

        async Task<(string?, string?)> Shown(string? agent)
        {
            var read = await ana.Do(service => service.Thread(sent.ThreadId, default), agent);
            return (read.Thread.Participant, read.Number);
        }
    }

    // An assistant needs no list either. The number comes with the message, and the user keeps every decision.
    [PlanningFact]
    public async Task AnAssistantWritesToANewNumberAndTheUserDecides()
    {
        const string agent = "Sample assistant";
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var task = await Job(ana, "Apply at Example");
        Task<SmsDraftResultDto> Save(SmsDraftRequestDto request) =>
            ana.Do(service => service.CreateDraft(request, default), agent);
        Task<SmsSendResultDto> Send(SmsDraftResultDto draft) =>
            ana.Do(service => service.SendDraft(draft.Id, new(draft.Preview.Approval), default), agent);

        var draft = await Save(
            new(
                ConversationEntry.Task,
                task,
                "Is the position open?",
                Number: "(514) 555-0120",
                Name: "Sam Recruiter"
            )
        );
        var sam = Assert.Single((await ana.Status()).Participants);
        Assert.Equal((draft.ParticipantId, "Sam Recruiter", "en"), (sam.Id, sam.Name, sam.Language));
        // The user did not take the responsibility, and nobody can do it for them.
        Assert.Equal("no_consent", draft.Preview.Problem);
        await SmsHarness.Refused("sms_blocked", 409, () => Send(draft));
        Assert.Empty(await ana.Letters());

        await ana.Answers();
        await Send(draft);
        await app.Settle();
        Assert.Equal("Ana Sample: Is the position open?" + Ending, (await ana.Last(Sam)).Text);

        // The same number is the same person, and the first answer already names them for the next message.
        var second = await Save(new(ConversationEntry.Task, task, "I can start in May.", Number: Sam));
        var third = await Save(
            new(ConversationEntry.Task, task, "I live close by.", ParticipantId: draft.ParticipantId)
        );
        Assert.All([second, third], other =>
        {
            Assert.Equal((draft.ParticipantId, draft.ThreadId), (other.ParticipantId, other.ThreadId));
            Assert.Null(other.Preview.Problem);
        });
        Assert.Equal(sam.Id, Assert.Single((await ana.Status()).Participants).Id);

        // The activity says that somebody joined the list, and neither who nor which number.
        var activity = JsonSerializer.Serialize(await app.Activity(ana.Id));
        Assert.Contains("sms_participant_create", activity);
        Assert.DoesNotContain("Recruiter", activity);
        Assert.DoesNotContain(Sam[2..], activity);
    }

    // Somebody joins the list with a saved message or not at all.
    [PlanningFact]
    public async Task ARefusedDraftAddsNobodyToTheList()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await Writer(app, Ana);
        var sam = await ana.Stranger(Sam);
        var task = await Job(ana, "Apply at Example");
        var weekly = await ana.Event("Standup", SmsHarness.Morning.AddDays(1), recurrence: "weekly");
        var good = new SmsDraftRequestDto(ConversationEntry.Task, task, "Hello", Number: Lee);

        await Refused("invalid_sms", 422, good with { ParticipantId = sam });
        await Refused("sms_participant_missing", 404, good with { Number = null });
        await Refused("sms_item_missing", 404, good with { ItemId = "unknown" });
        await Refused(
            "sms_occurrence_required",
            409,
            good with
            {
                ItemKind = ConversationEntry.Event,
                ItemId = weekly,
            }
        );
        await Refused("invalid_sms", 422, good with { Name = "Two\nlines" });
        await Refused("invalid_sms", 422, good with { Language = "pt" });
        await Refused("invalid_sms", 422, good with { Text = new string('x', SmsLimits.MaxText + 1) });
        // What fails last takes the person back with it.
        await using var db = app.Db(ana.Id);
        var line = await db.Lines.Select(row => row.Id).SingleAsync();
        await app.Admin(service => service.EndAssignment(line, default));
        await Refused("sms_number_required", 409, good);
        Assert.Equal(sam, Assert.Single((await ana.Status()).Participants).Id);

        Task Refused(string code, int status, SmsDraftRequestDto request) =>
            SmsHarness.Refused(code, status, () => ana.Do(service => service.CreateDraft(request, default)));
    }

    [PlanningFact]
    public async Task EveryMessageStartsWithTheFirstAndLastNameOfTheUserAndTheFirstOneSaysHowToStop()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await Writer(app, Ana);
        var sam = await ana.Stranger(Sam);
        var task = await Job(ana, "Apply at Example");

        // Without the whole name nothing goes to another person.
        foreach (var name in new[] { "Ana", "DayByDay" })
        {
            await SmsHarness.Refused("invalid_sms", 422, () =>
                ana.Choose(settings => settings with { SenderName = name })
            );
        }
        await ana.Choose(settings => settings with { SenderName = "" });
        Assert.Equal("no_sender", (await Draft(ana, task, sam, "Hello")).Preview.Problem);
        await ana.Choose(settings => settings);

        // There is no appointment to speak of, so the user has to say what it is about.
        var draft = await Draft(ana, task, sam, "", title: true);
        Assert.Equal("no_text", draft.Preview.Problem);
        await SmsHarness.Refused("sms_blocked", 409, () =>
            ana.Do(service => service.SendDraft(draft.Id, new(draft.Preview.Approval), default))
        );
        var changed = await ana.Do(service =>
            service.UpdateDraft(
                draft.Id,
                new(draft.Version, "Is the position still open?", IncludeTitle: true),
                default
            )
        );
        Assert.Null(changed.Preview.Problem);
        Assert.Equal(
            $"Ana Sample about \"Apply at Example\": Is the position still open?{Ending}",
            changed.Preview.Text
        );
        await ana.Do(service => service.SendDraft(changed.Id, new(changed.Preview.Approval), default));
        await app.Settle();
        var first = await ana.Last(Sam);
        Assert.Equal((SmsStates.Delivered, changed.Preview.Text), (first.State, first.Text));

        // The answer reaches the user's phone, and so does theirs the person, from the same number.
        await ana.Says("Yes, please call me.", sam);
        await app.Settle();
        Assert.Contains("\"Yes, please call me.\"", (await ana.Last(Ana)).Text);
        await ana.Says("Thank you, I will");
        await app.Settle();
        var second = await ana.Last(Sam);
        Assert.Equal((SmsStates.Delivered, "Ana Sample: Thank you, I will"), (second.State, second.Text));
        // So does one about something else, because the phone knows by now how to stop.
        await Write(ana, await Job(ana, "Apply at Sample"), sam, "I also applied here");
        Assert.Equal("Ana Sample: I also applied here", (await ana.Last(Sam)).Text);

        // So do the answers to a request for help and to a withdrawal, which the provider does not confirm in other words.
        await ana.Says("AIDE", sam);
        await ana.Says("Please stop texting me", sam);
        await app.Settle();
        var texts = (await ana.Letters())
            .Where(letter => letter.To == Sam)
            .Select(letter => letter.Text)
            .ToArray();
        Assert.Equal(5, texts.Length);
        Assert.All(texts, text => Assert.Contains("Ana Sample", text));
        Assert.All(texts, text => Assert.DoesNotContain("DayByDay", text));
    }

    [PlanningFact]
    public async Task ThePersonsOwnAgreementTakesItsPlace()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await Writer(app, Ana);
        var sam = await ana.Guest("Sam Guest", Sam);
        var visit = await ana.Event("Interview", SmsHarness.Morning.AddHours(28));
        var preview = new SmsPreviewRequestDto(ConversationEntry.Event, visit, sam, Text: "See you there");
        var before = await ana.Do(service => service.Preview(preview, default));
        Assert.Null(before.Problem);
        Assert.DoesNotContain("your appointment", before.Text);

        await ana.Agreed(sam);
        var person = await ana.Person(sam);
        Assert.Equal((true, false), (person.Consented, person.Responsible));
        var after = await ana.Do(service => service.Preview(preview, default));
        Assert.StartsWith("Ana Sample: your appointment: Tue, Dec 29, 2:00 pm", after.Text);
        Assert.Single(await ana.Do(service => service.Consents(sam, default)));

        // What they agreed to does not depend on the user's responsibility.
        await ana.Choose(settings => settings with { Responsibility = false });
        Assert.Null((await ana.Do(service => service.Preview(preview, default))).Problem);
    }

    [PlanningFact]
    public async Task AfterTwoMessagesThePersonHasToAnswerFirst()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await Writer(app, Ana);
        var sam = await ana.Stranger(Sam);
        var first = await Write(ana, await Job(ana, "Apply at Example"), sam, "Is the position open?");
        // One that still waits counts as well, and so does one about something else.
        var other = await Job(ana, "Apply at Sample");
        await Write(ana, other, sam, "Is this one open?");
        var third = await Draft(ana, other, sam, "Hello again");
        Assert.Equal("unanswered", third.Preview.Problem);
        await app.Settle();
        Assert.Equal("unanswered", (await ana.Thread(first.ThreadId)).Problem);
        await SmsHarness.Refused("sms_blocked", 409, () => ana.Answer(first.ThreadId, "Hello?"));
        Assert.Equal(2, (await ana.Letters()).Count(letter => letter.To == Sam));

        // Asking for help is no answer, and removing the person starts nothing over.
        await ana.Says("AIDE", sam);
        await app.Settle();
        Assert.Equal("unanswered", (await ana.Thread(first.ThreadId)).Problem);
        await ana.Do(service => service.RemoveParticipant(sam, default));
        var again = await ana.Stranger(Sam);
        Assert.NotEqual(sam, again);
        Assert.Equal("unanswered", (await Draft(ana, other, again, "Hello again")).Preview.Problem);

        // Any words of theirs are an answer. The conversations closed with the person, so these start a new one.
        await ana.Says("Yes, it is. Who are you?", again);
        var answered = (await ana.Threads(new(ParticipantId: again))).Items[0];
        Assert.Equal((null, "Yes, it is. Who are you?"), (answered.ItemKind, answered.LastText));
        await Write(ana, other, again, "I am Ana, the applicant");
        await app.Settle();
        Assert.Equal("Ana Sample: I am Ana, the applicant", (await ana.Last(Sam)).Text);

        // Someone who agreed has no such limit.
        var lee = await ana.Friend("Lee Guest", Lee);
        foreach (var words in new[] { "One", "Two", "Three" })
        {
            await Write(ana, await Job(ana, words), lee, words);
        }
    }

    [PlanningFact]
    public async Task NobodyAnswersForAPersonWhoSaidNo()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await Writer(app, Ana);
        var ben = await Writer(app, Ben);
        var sam = await ana.Stranger(Sam);
        var his = await ben.Stranger(Sam);
        var task = await Job(ana, "Apply at Example");
        var waiting = await Write(ben, await Job(ben, "Call"), his, "Hello");
        await Write(ana, task, sam, "Is the position open?");
        await ana.Says("STOP", sam);
        await app.Settle();
        Assert.All(await ana.Letters(), letter =>
            Assert.Equal((SmsStates.Suppressed, "opted_out"), (letter.State, letter.Reason))
        );
        Assert.Equal("opted_out", (await ben.Thread(waiting.ThreadId)).Problem);
        // Their word is a record of its own, although they never agreed to anything.
        var refusal = Assert.Single(await ana.Do(service => service.Consents(sam, default)));
        Assert.Equal((false, ConsentEntry.Reply), (refusal.Granted, refusal.Method));

        // START allows a new consent of the person and nothing else, for every user of the number's service.
        await ana.Says("START", sam);
        await app.Settle();
        Assert.Equal("declined", (await Draft(ana, task, sam, "Hello")).Preview.Problem);
        foreach (var (owner, guest) in new[] { (ana, sam), (ben, his) })
        {
            var person = await owner.Person(guest);
            Assert.Equal(
                (false, false, true, false),
                (person.Consented, person.Responsible, person.Declined, person.Suppressed)
            );
        }
        // Neither removing the person, nor taking the responsibility again, nor another service number changes it.
        await ana.Do(service => service.RemoveParticipant(sam, default));
        await ana.Choose(settings => settings with { Responsibility = false });
        await ana.Answers();
        var again = await ana.Stranger(Sam);
        Assert.Equal("declined", (await Draft(ana, task, again, "Hello")).Preview.Problem);
        await Move(app, ana);
        await ana.Answers();
        Assert.True((await ana.Person(again)).Declined);
        await ana.Agreed(again);
        Assert.True((await ana.Person(again)).Consented);
        Assert.Null((await Draft(ana, task, again, "Hello")).Preview.Problem);

        // Someone can also say it aloud, and the user keeps that.
        var lee = await ana.Stranger(Lee);
        var sent = await Write(ana, await Job(ana, "Apply at Sample"), lee, "Is the position open?");
        await ana.Do(service =>
            service.RecordConsent(
                lee,
                new(false, ConsentEntry.Spoken, app.Clock.Now, "", SmsNotice.Version),
                default
            )
        );
        await app.Settle();
        var letter = (await ana.Last(Lee));
        Assert.Equal((SmsStates.Suppressed, "no_consent"), (letter.State, letter.Reason));
        Assert.Equal("declined", (await ana.Thread(sent.ThreadId)).Problem);
    }

    // The number and its account at the provider are what the user puts at risk, so it is asked again for another number.
    [PlanningFact]
    public async Task ItHoldsForOneServiceNumberAndForWhicheverPhoneTheUserHas()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await Writer(app, Ana);
        var sam = await ana.Stranger(Sam);
        await ana.Says("STOP");
        await ana.Says("START");
        Assert.True(await Responsible(ana, sam));
        app.Caller.SignedInUtc = app.Clock.Now;
        Assert.True(await ana.Prove(await ana.Ask("+14165550119")));
        Assert.NotNull((await ana.Status()).Phone!.ResponsibleSinceUtc);
        Assert.True(await Responsible(ana, sam));

        await Move(app, ana);
        Assert.Null((await ana.Status()).Phone!.ResponsibleSinceUtc);
        Assert.False(await Responsible(ana, sam));
        await ana.Answers();
        Assert.True(await Responsible(ana, sam));

        // It is of one user.
        var ben = await app.Owner(Ben);
        Assert.Null((await ben.Status()).Phone!.ResponsibleSinceUtc);
        Assert.False(await Responsible(ben, await ben.Stranger(Sam)));
    }

    // Another service number for the same account.
    private static async Task Move(SmsHarness app, SmsOwner owner)
    {
        await using var db = app.Db(owner.Id);
        var line = await db
            .Assignments.Where(row => row.EndedUtc == null)
            .Select(row => row.LineId)
            .SingleAsync();
        await app.Admin(service => service.EndAssignment(line, default));
        await app.Assign(await app.SimulatedLine("Another"), owner);
    }

    // The list fills itself with every number that the user texts, so it empties itself as well.
    [PlanningFact]
    public async Task ANumberLeavesTheListWithItsLastConversation()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await Writer(app, Ana);
        var task = await Job(ana, "Apply at Example");
        var sam = await ana.Stranger(Sam);
        var stopped = await ana.Stranger(Lee);
        var agreed = await ana.Friend("Kim Guest", "+15145550122");
        await Write(ana, task, sam, "Is the position open?");
        await Write(ana, task, stopped, "Is the position open?");
        await app.Settle();
        await ana.Says("STOP", stopped);
        await app.Pass(TimeSpan.FromDays(100));
        var kept = await ana.Stranger("+15145550123");
        await app.Pass(TimeSpan.FromDays(79));
        Assert.Equal(4, (await ana.Status()).Participants.Length);

        await app.Pass(TimeSpan.FromDays(2));
        Assert.Equal(0, (await ana.Threads()).Total);
        Assert.Equal(
            new[] { agreed, kept }.Order(),
            (await ana.Status()).Participants.Select(person => person.Id).Order()
        );
        await using var db = app.Db(ana.Id);
        Assert.All(await db.Participants.Where(row => row.RemovedUtc != null).ToArrayAsync(), row =>
            Assert.Equal(("", ""), (row.Name, row.Number))
        );
        Assert.Equal(2, await db.Participants.CountAsync(row => row.RemovedUtc != null));

        // The number can be typed again. Whoever opted out still did.
        Assert.True(await Responsible(ana, await ana.Stranger(Sam)));
        var back = await ana.Person(await ana.Stranger(Lee));
        Assert.Equal((true, true, false), (back.Suppressed, back.Declined, back.Responsible));
    }

    // In live mode it has a switch of its own, on top of the ones for messages with other people.
    [PlanningFact]
    public async Task InLiveModeAnAdminTurnsItOnAndCanStopItAtOnce()
    {
        const string sam = "+15145550220";
        await using var app = await SmsHarness.StartLive(database);
        app.Settings[Variables.SmsLiveResponsibility] = "0";
        var ana = await app.LiveOwner("+14165550210");
        Assert.False((await ana.Status()).Features.Responsibility);
        await SmsHarness.Refused("sms_responsibility_off", 409, () => ana.Answers());
        Assert.Null((await ana.Status()).Phone!.ResponsibleSinceUtc);

        app.Settings[Variables.SmsLiveResponsibility] = "1";
        await ana.Answers();
        var guest = await ana.Stranger(sam);
        var task = await Job(ana, "Apply at Example");
        await Write(ana, task, guest, "Is the position open?");
        var draft = await Draft(ana, task, guest, "Hello");

        // Turned off again, it keeps back what was approved a moment ago, and every new message.
        app.Settings[Variables.SmsLiveResponsibility] = "0";
        await app.Tick();
        Assert.Empty(app.Twilio.Outbound);
        var waiting = (await ana.Last(sam));
        Assert.Equal((SmsStates.Pending, "not_enabled"), (waiting.State, waiting.Reason));
        var saved = await ana.Do(service => service.Draft(draft.Id, default));
        Assert.Equal("not_enabled", saved.Preview.Problem);
        // The other settings can still be saved, and so can the end of the responsibility.
        await ana.Choose(settings => settings with { LeadMinutes = 45 });
        // A person who agreed gets theirs.
        var lee = await ana.Friend("Lee Guest", "+15145550221");
        await Write(ana, task, lee, "Hello");
        await app.Tick();
        Assert.Equal("+15145550221", Assert.Single(app.Twilio.Outbound).To);

        app.Settings[Variables.SmsLiveResponsibility] = "1";
        await app.Pass(TimeSpan.FromMinutes(5));
        var sent = app.Twilio.Outbound.Last();
        Assert.Equal(sam, sent.To);
        Assert.StartsWith("Ana Sample: Is the position open?", sent.Body);
        Assert.EndsWith(Ending, sent.Body);
    }
}
