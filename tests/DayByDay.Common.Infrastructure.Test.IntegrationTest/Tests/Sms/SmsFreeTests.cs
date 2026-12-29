using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Sms.Constants;
using DayByDay.Models.Sms.Dtos.Sms;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Sms;

// Texts of anybody to the service number, also about no task or event: who can read them, what the user can do with them,
// and how little a stranger can cause.
[Collection("planning")]
public sealed class SmsFreeTests(PlanningDatabase database)
{
    private const string Ana = "+14165550110";
    private const string Ben = "+14165550111";
    private const string Sam = "+15145550120";
    private const string Somebody = "+15145550129";
    private const string Agent = "Sample assistant";

    private static readonly DateTimeOffset Tomorrow = SmsHarness.Morning.AddHours(28);

    private static async Task<SmsThreadSummaryDto> Only(SmsOwner owner) =>
        Assert.Single((await owner.Threads()).Items);

    private static async Task<string?[]> Outcomes(SmsHarness app)
    {
        await using var db = app.Db();
        return await db
            .Receipts.IgnoreQueryFilters()
            .OrderBy(row => row.CreatedUtc)
            .Select(row => row.Outcome)
            .ToArrayAsync();
    }

    // ---- arrival ----

    [PlanningFact]
    public async Task AnybodyCanWriteAndOnlyTheUserReadsItAndNoPhoneRings()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var ben = await app.Owner(Ben);
        await ana.Hears("(514) 555-0129", "Is this the dentist?");
        var free = await Only(ana);
        Assert.Equal(
            ("guest", null, null, null, false),
            (free.Kind, free.ItemKind, free.ItemId, free.Title, free.ItemRemoved)
        );
        Assert.Empty(free.Links);
        Assert.Equal(
            ("+1 514-555-0129", "Is this the dentist?", 1, false, null),
            (free.Participant, free.LastText, free.Unread, free.NeedsReview, free.ConfirmedUtc)
        );
        var read = await ana.Thread(free.Id);
        Assert.Equal(("+1 514-555-0129", null), (read.Number, read.Problem));
        var text = Assert.Single(read.Messages);
        Assert.Equal(
            (MessageEntry.In, MessageEntry.Answer, "Is this the dentist?", null, false),
            (text.Direction, text.Kind, text.Text, text.Reason, text.NeedsReview)
        );
        Assert.Null(text.Effect);
        // The sender is on the list, so that the user can name or block them. They agreed to nothing.
        var person = Assert.Single((await ana.Status()).Participants);
        Assert.Equal(
            ("", "+1 514-555-0129", false, false, false),
            (person.Name, person.Label, person.Consented, person.Responsible, person.Blocked)
        );
        // The page counts it, and the user's own phone gets nothing, because a stranger must not make it ring.
        var status = await ana.Status();
        Assert.Equal((1, 0, 1), (status.Unread, status.NeedsReview, status.Waiting));
        Assert.Empty(await ana.Letters());
        Assert.Empty(app.OpenAi.Prompts);

        // More words of the same phone stay together, and the time in which they are kept starts again.
        await app.Pass(TimeSpan.FromDays(3));
        await ana.Hears(Somebody, "Hello?");
        var again = await Only(ana);
        Assert.Equal((free.Id, "Hello?", 2), (again.Id, again.LastText, again.Unread));

        // Nobody else sees any of it, and the activity names neither the sender nor the words.
        Assert.Equal((0, 0), ((await ben.Threads()).Total, (await ben.Status()).Participants.Length));
        await SmsHarness.Refused("sms_conversation_missing", 404, () => ben.Thread(free.Id));
        var entry = (await app.Activity(ana.Id)).Items.First(item => item.Action == "sms_answer");
        Assert.DoesNotContain("dentist", entry.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0129", entry.ToString());
    }

    // The filters of the Messages page and of a record know what a free conversation is.
    [PlanningFact]
    public async Task AFreeConversationIsFoundAndLinkedLikeAnyOther()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var lunch = await ana.Event("Lunch", Tomorrow);
        var chore = await ana.Todo("Call the garage", due: null);
        await ana.Hears(Somebody, "Your winter tires are ready");
        var free = await Only(ana);
        Assert.Equal(free.Id, Assert.Single((await ana.Threads(new(Search: "WINTER"))).Items).Id);
        Assert.Equal(free.Id, Assert.Single((await ana.Threads(new(Search: "555-0129"))).Items).Id);
        Assert.Equal(free.Id, Assert.Single((await ana.Threads(new(Unread: true))).Items).Id);
        Assert.Empty((await ana.Threads(new(Search: "lunch"))).Items);
        Assert.Empty((await ana.Threads(new(ItemKind: ConversationEntry.Task, ItemId: chore))).Items);

        Assert.True(await ana.Link(free.Id, ConversationEntry.Task, chore));
        Assert.True(await ana.Link(free.Id, ConversationEntry.Event, lunch));
        var linked = Assert.Single(
            (await ana.Threads(new(ItemKind: ConversationEntry.Task, ItemId: chore))).Items
        );
        Assert.Equal((free.Id, null), (linked.Id, linked.ItemKind));
        Assert.Equal(
            ["Call the garage", "Lunch"],
            linked.Links.Select(link => link.Title).Order(StringComparer.Ordinal)
        );
        // It began with none of them, so every one can go again.
        await ana.Link(free.Id, ConversationEntry.Event, lunch, linked: false);
        await ana.Link(free.Id, ConversationEntry.Task, chore, linked: false);
        Assert.Empty((await Only(ana)).Links);
        // A record that is deleted takes its link along and nothing of the conversation.
        await ana.Link(free.Id, ConversationEntry.Event, lunch);
        await ana.DeleteEvent(lunch);
        free = await Only(ana);
        Assert.Empty(free.Links);
        Assert.Equal(("open", null), (free.State, (await ana.Thread(free.Id)).Problem));
    }

    [PlanningFact]
    public async Task ACompanyThatOnlySendsHasItsNameAndTakesNoAnswer()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Answers();
        await ana.Hears("ParcelCo", "Your parcel arrives today");
        await ana.Hears("22395", "Your parcel is at the door");
        var people = (await ana.Status()).Participants;
        Assert.Equal(
            [("22395", "", "22395"), ("ParcelCo", "ParcelCo", "ParcelCo")],
            people
                .Select(person => (person.Label, person.Name, person.MaskedNumber))
                .OrderBy(person => person.Label, StringComparer.Ordinal)
        );
        foreach (var thread in (await ana.Threads()).Items)
        {
            Assert.Equal("sends_only", (await ana.Thread(thread.Id)).Problem);
            await SmsHarness.Refused("sms_blocked", 409, () => ana.Answer(thread.Id, "Thank you"));
        }
        var task = await ana.Todo("Ask about the parcel", due: null);
        var draft = await ana.Do(service =>
            service.CreateDraft(new(ConversationEntry.Task, task, "Where is it?", people[0].Id), default)
        );
        Assert.Equal("sends_only", draft.Preview.Problem);
        Assert.Empty(await ana.Letters());
    }

    // A company writes "reply STOP" to everybody. Those are its words and no wish of the user or about the user.
    [PlanningFact]
    public async Task TheWordStopCountsOnlyWhenSomebodyAsksForIt()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Answers();
        await ana.Hears("22395", "Sale until Friday. No more texts: reply STOP");
        await ana.Hears(Somebody, "Please stop texting me about the car, I sold it");
        Assert.Equal(2, (await ana.Threads()).Total);
        Assert.All((await ana.Status()).Participants, person => Assert.False(person.Suppressed));

        // The bare word is one. Nobody is told about somebody whom the user never had to do with, and it still counts.
        const string other = "+15145550128";
        foreach (var word in new[] { "STOP", "HELP", "START", "STOP" })
        {
            await ana.Hears(other, word);
        }
        Assert.Equal(2, (await ana.Threads()).Total);
        Assert.Equal(4, (await Outcomes(app)).Count(outcome => outcome == "unknown_sender"));
        Assert.Empty(await ana.Letters());
        var person = await ana.Person(await ana.Stranger(other));
        Assert.True(person.Suppressed);

        // After a message to them the same words are about the messages of the user.
        var known = (await ana.Threads(new(Search: "car"))).Items[0];
        await ana.Answer(known.Id, "Sorry, wrong number");
        await app.Settle();
        await ana.Hears(Somebody, "Please stop texting me");
        Assert.Equal("opted_out", (await ana.Thread(known.Id)).Problem);
    }

    // ---- the answer of the user ----

    // Somebody who writes first can be answered. That gives no right to write to them about anything else.
    [PlanningFact]
    public async Task WhoeverWroteCanBeAnsweredAndNothingMore()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Hears(Somebody, "Hi, is the bike still for sale?");
        var free = await Only(ana);
        var preview = await ana.Do(service => service.Preview(new(ThreadId: free.Id, Text: "Yes"), default));
        Assert.Equal(("Ana Sample: Yes. Reply STOP to opt out.", null), (preview.Text, preview.Problem));
        await ana.Answer(free.Id, "Yes");
        await app.Settle();
        var sent = await ana.Last(Somebody);
        Assert.Equal(
            ("Ana Sample: Yes. Reply STOP to opt out.", SmsStates.Delivered, free.Id),
            (sent.Text, sent.State, sent.Thread)
        );

        // From now on the user waits for them, so their own phone says that an answer came. An answer from there goes back.
        await ana.Hears(Somebody, "Great, can I see it today?");
        Assert.Equal(
            "DayByDay: the number ending in 0129 wrote: \"Great, can I see it today?\" Reply with your answer,"
                + " or open DayByDay. Reply STOP to opt out.",
            (await ana.Last(Ana)).Text
        );
        Assert.True((await Only(ana)).NeedsReview);
        await ana.Says("Come at five");
        Assert.Equal("Ana Sample: Come at five", (await ana.Last(Somebody)).Text);
        Assert.False((await Only(ana)).NeedsReview);

        // Two messages without a word of theirs are the most.
        await ana.Answer(free.Id, "Are you coming?");
        Assert.Equal("unanswered", (await ana.Thread(free.Id)).Problem);
        await ana.Hears(Somebody, "On my way");
        Assert.Null((await ana.Thread(free.Id)).Problem);

        // About a task they agreed to nothing, and nobody took the responsibility.
        var guest = Assert.Single((await ana.Status()).Participants).Id;
        var dinner = await ana.Event("Dinner", Tomorrow);
        var draft = await ana.Do(service =>
            service.CreateDraft(new(ConversationEntry.Event, dinner, "Dinner?", guest), default)
        );
        Assert.Equal("no_consent", draft.Preview.Problem);
        await SmsHarness.Refused("sms_blocked", 409, () =>
            ana.Do(service => service.SendDraft(draft.Id, new(draft.Preview.Approval), default))
        );
        Assert.DoesNotContain(await ana.Letters(), letter => letter.Text.Contains("Dinner"));
    }

    // An assistant reads and answers it like every conversation, without the number and with the approval of the user.
    [PlanningFact]
    public async Task AnAssistantAnswersWithApprovalAndSeesNoNumber()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Hears(Somebody, "Is the bike still for sale?");
        var free = await Only(ana);
        var seen = await ana.Do(service => service.Thread(free.Id, default), Agent);
        Assert.Null(seen.Number);
        Assert.Equal("+1 \u2022\u2022\u2022 \u2022\u2022\u2022 0129", seen.Thread.Participant);
        Assert.Equal((null, null), (seen.Thread.ItemKind, seen.Thread.Title));
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            ana.Do(service => service.Reply(free.Id, new("It is"), default), Agent)
        );
        Assert.Equal("sms_approval_required", refused.Message);
        var approval = (string)refused.Details!["approval"]!;
        await ana.Do(service => service.Reply(free.Id, new("It is", approval), default), Agent);
        Assert.Equal("Ana Sample: It is. Reply STOP to opt out.", (await ana.Last(Somebody)).Text);
        Assert.Equal(Agent, (await ana.Thread(free.Id)).Messages.Last().Agent);
    }

    // ---- codes ----

    // Whoever reads such a code can use it, so it stays between the phone company and the user.
    [PlanningFact]
    public async Task ACodeIsForTheEyesOfTheUserOnly()
    {
        const string text = "Your verification code is 482913. Never share it.";
        const string hidden = "[This text has a code. Only the user can read it, in DayByDay.]";
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Sorts();
        await ana.Hears("72975", text);
        var free = await Only(ana);
        Assert.Equal(text, free.LastText);
        Assert.Equal(text, Assert.Single((await ana.Thread(free.Id)).Messages).Text);
        Assert.Equal(1, (await ana.Threads(new(Search: "482913"))).Total);

        var page = await ana.Do(service => service.Threads(new(), default), Agent);
        Assert.Equal(hidden, Assert.Single(page.Items).LastText);
        var read = await ana.Do(service => service.Thread(free.Id, default), Agent);
        Assert.Equal(hidden, Assert.Single(read.Messages).Text);
        // The search answers no question about it either.
        Assert.Equal(
            0,
            (await ana.Do(service => service.Threads(new(Search: "482913"), default), Agent)).Total
        );
        Assert.Empty(app.OpenAi.Prompts);
        Assert.Empty(await ana.Letters());

        // An answer of somebody whom the user asked brings a notice to their phone, and an assistant reads no code there.
        await ana.Hears(Somebody, "Hello, I have the key");
        var other = (await ana.Threads(new(Search: "key"))).Items[0];
        await ana.Answer(other.Id, "What is the code of the door?");
        await app.Settle();
        app.OpenAi.Prompts.Clear();
        await ana.Hears(Somebody, "The code of the door is 4417");
        Assert.Contains("The code of the door is 4417", (await ana.Last(Ana)).Text);
        read = await ana.Do(service => service.Thread(other.Id, default), Agent);
        Assert.DoesNotContain(read.Messages, message => message.Text.Contains("4417"));
        Assert.Contains((await ana.Thread(other.Id)).Messages, message => message.Text.Contains("4417"));
        Assert.Empty(app.OpenAi.Prompts);
    }

    // ---- blocking ----

    [PlanningFact]
    public async Task ABlockedPersonReachesNobodyAndGetsNothing()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Answers();
        await ana.Hears(Somebody, "You won a prize");
        var free = await Only(ana);
        var person = free.ParticipantId!.Value;
        await ana.Answer(free.Id, "No, thank you");
        await app.Settle();
        await ana.Hears(Somebody, "Really, you won");
        app.Settings[Variables.SmsStop] = "1";
        await ana.Answer(free.Id, "This one still waits");
        await ana.Do(service => service.BlockParticipant(person, new(true), default));
        app.Settings[Variables.SmsStop] = "0";
        await app.Settle();

        // The conversation stays to be read, asks for nothing any more and sends nothing.
        free = await Only(ana);
        Assert.Equal(("closed", 0, false), (free.State, free.Unread, free.NeedsReview));
        Assert.Equal("closed", (await ana.Thread(free.Id)).Problem);
        Assert.Equal(0, (await ana.Status()).Waiting);
        var last = await ana.Last(Somebody);
        Assert.Equal((SmsStates.Cancelled, "person_blocked"), (last.State, last.Reason));
        Assert.True((await ana.Person(person)).Blocked);

        // What they write now is not kept, and no message to them is possible.
        await ana.Hears(Somebody, "One more prize");
        Assert.Equal(
            ["You won a prize", "Really, you won"],
            (await ana.Thread((await Only(ana)).Id))
                .Messages.Where(message => message.Direction == MessageEntry.In)
                .Select(message => message.Text)
        );
        Assert.Equal("person_blocked", (await Outcomes(app))[^1]);
        await using (var db = app.Db())
        {
            Assert.Equal(0, await db.Receipts.IgnoreQueryFilters().CountAsync(row => row.Payload != null));
        }
        var lunch = await ana.Event("Lunch", Tomorrow);
        var preview = await ana.Do(service =>
            service.Preview(new(ConversationEntry.Event, lunch, person, Text: "Hi"), default)
        );
        Assert.Equal("person_blocked", preview.Problem);
        // Twice is as good as once, and their opt-out always counts.
        Assert.True(await ana.Do(service => service.BlockParticipant(person, new(true), default)));
        await ana.Hears(Somebody, "STOP");
        Assert.True((await ana.Person(person)).Suppressed);

        // The user changes their mind. What was not kept does not come back.
        await ana.Do(service => service.BlockParticipant(person, new(false), default));
        await ana.Hears(Somebody, "START");
        await ana.Hears(Somebody, "Hello again");
        var threads = (await ana.Threads()).Items;
        Assert.Equal(2, threads.Length);
        Assert.Equal(("Hello again", 1), (threads[0].LastText, threads[0].Unread));
        Assert.False((await ana.Person(person)).Blocked);
        Assert.Equal(2, (await ana.Actions()).Count(action => action == "sms_participant_update"));
        await SmsHarness.Refused("sms_participant_missing", 404, () =>
            ana.Do(service => service.BlockParticipant(Guid.NewGuid(), new(true), default))
        );
    }

    // ---- limits ----

    [PlanningFact]
    public async Task NobodyCanFloodTheUser()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        var sam = await ana.Friend("Sam Guest", Sam);
        await ana.Invite(await ana.Event("Lunch", Tomorrow), sam);
        await app.Settle();
        await ana.Hears(Somebody, "The first one");
        // The counters as a hundred senders of one day leave them.
        await using (var db = app.Db())
        {
            await db
                .Counters.Where(row => row.Kind == "strangers")
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Count, 100));
        }
        await ana.Hears("+15145550127", "One more stranger");
        Assert.Equal("too_many", (await Outcomes(app))[^1]);
        // The people of the user still reach them, and so does somebody who wrote before.
        await ana.Says("Which gate?", sam);
        await ana.Hears(Somebody, "The second one");
        Assert.Equal(["The second one", "Which gate?"], await Texts());
        await app.Pass(TimeSpan.FromHours(24));
        await ana.Hears("+15145550127", "The next day");
        Assert.Equal("The next day", (await Texts())[0]);

        // One phone cannot fill the pages either.
        await ana.Hears(Somebody, "Number 200");
        await using (var db = app.Db())
        {
            await db
                .Counters.Where(row => row.Kind == "inbound")
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Count, 200));
        }
        await ana.Hears(Somebody, "Number 201");
        Assert.Equal("too_many", (await Outcomes(app))[^1]);
        Assert.DoesNotContain("Number 201", await Texts());

        async Task<string[]> Texts() =>
            [.. (await ana.Threads(new(Unread: true))).Items.Select(thread => thread.LastText!)];
    }

    // People who write first fill at most half of the list, so the user can always text somebody new.
    [PlanningFact]
    public async Task StrangersDoNotFillTheListOfPeople()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Answers();
        await ana.Hears(Somebody, "The first one");
        await using (var db = app.Db(ana.Id))
        {
            var row = await db.Participants.AsNoTracking().SingleAsync();
            db.Participants.AddRange(
                Enumerable
                    .Range(0, (SmsLimits.MaxParticipants / 2) - 1)
                    .Select(index => new ParticipantEntry
                    {
                        Id = Guid.NewGuid(),
                        UserId = ana.Id,
                        Name = "",
                        Number = "",
                        Digest = Convert.ToHexStringLower(
                            System.Security.Cryptography.SHA256.HashData(BitConverter.GetBytes(index))
                        ),
                        Language = "en",
                        Version = 1,
                        CreatedUtc = row.CreatedUtc,
                        UpdatedUtc = row.UpdatedUtc,
                    })
            );
            await db.SaveChangesAsync();
        }
        await ana.Hears("+15145550127", "One too many");
        // The words are not lost. They wait in the list to review, and the user makes room.
        var left = Assert.Single(await ana.Reviews());
        Assert.Equal(("list_full", "One too many"), (left.Reason, left.Text));
        Assert.Equal(1, (await ana.Threads()).Total);
        await ana.Hears(Somebody, "Still here");
        Assert.Equal("Still here", (await Only(ana)).LastText);
        await ana.Stranger("+15145550126");
    }

    // ---- live ----

    [PlanningFact]
    public async Task WithTheProviderItWorksTheSameAndOnlyCanadaIsAnswered()
    {
        const string ana = "+14165550210";
        await using var app = await SmsHarness.StartLive(database);
        var owner = await app.LiveOwner(ana);
        await app.Receive("+15145550229", "Is the bike still for sale?");
        await app.Receive("+442079460018", "Hello from London");
        await app.Receive("ParcelCo", "Your parcel is here");
        await app.Receive("+15145550228", "", change: fields =>
        {
            fields["NumMedia"] = "1";
            fields["MediaUrl0"] = "https://api.twilio.com/2010-04-01/Accounts/AC1/Messages/MM1/Media/ME1";
        });
        await app.Tick();
        var threads = (await owner.Threads()).Items;
        var problems = new List<(string?, string?)>();
        foreach (var thread in threads)
        {
            problems.Add((thread.Participant, (await owner.Thread(thread.Id)).Problem));
        }
        Assert.Equal(
            [
                ("+1 514-555-0228", null),
                ("+1 514-555-0229", null),
                ("+442079460018", "country"),
                ("ParcelCo", "sends_only"),
            ],
            problems.OrderBy(item => item.Item1, StringComparer.Ordinal)
        );
        // A picture is not opened, and the user is told that one came.
        var picture = threads.Single(thread =>
            thread.Participant!.EndsWith("0228", StringComparison.Ordinal)
        );
        Assert.True(picture.NeedsReview);
        Assert.Equal("file", Assert.Single((await owner.Thread(picture.Id)).Messages).Reason);
        Assert.DoesNotContain(app.Twilio.Requests, request => request.Path.Contains("Media"));
        Assert.Empty(app.Twilio.Outbound);

        var bike = threads.Single(thread => thread.Participant!.EndsWith("0229", StringComparison.Ordinal));
        await owner.Answer(bike.Id, "It is");
        await app.Tick();
        var sent = Assert.Single(app.Twilio.Outbound);
        Assert.Equal(("+15145550229", "Ana Sample: It is. Reply STOP to opt out."), (sent.To, sent.Body));
        // An admin who has not turned on contextual replies keeps the answer in DayByDay.
        app.Settings[Variables.SmsLiveReplies] = "0";
        Assert.Equal("not_enabled", (await owner.Thread(bike.Id)).Problem);
    }

    // What a stranger wrote goes with its time, and the person with it. A blocked one stays blocked.
    [PlanningFact]
    public async Task OldTextsGoAndABlockStays()
    {
        await using var app = await SmsHarness.Start(database);
        var ana = await app.Owner(Ana);
        await ana.Hears(Somebody, "The first one");
        await ana.Hears("+15145550127", "You won a prize");
        var blocked = (await ana.Threads(new(Search: "prize"))).Items[0].ParticipantId!.Value;
        await ana.Do(service => service.BlockParticipant(blocked, new(true), default));
        await app.Pass(TimeSpan.FromDays(181));
        Assert.Equal(0, (await ana.Threads()).Total);
        Assert.Equal(blocked, Assert.Single((await ana.Status()).Participants).Id);
        await ana.Hears("+15145550127", "Another prize");
        Assert.Equal(0, (await ana.Threads()).Total);
        // Taking them off the list ends the block too.
        await ana.Do(service => service.RemoveParticipant(blocked, default));
        await ana.Hears("+15145550127", "And another one");
        Assert.Equal("And another one", (await Only(ana)).LastText);
    }
}
