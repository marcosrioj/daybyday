using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

[Collection("planning")]
public sealed class MessageReplayTests(PlanningDatabase database)
{
    private static async Task<Dictionary<string, string?>> Processing(MessageRoute way, string action)
    {
        var app = way.App;
        var user = way.Owner.Id;
        var entry = (await app.Activity(user)).Items.First(row => row.Action == action);
        var changes = (await app.Changes(user, entry.Id))
            .Where(change => change.Field.StartsWith("Message · ", StringComparison.Ordinal))
            .ToDictionary(change => change.Field["Message · ".Length..], change => change.After);
        Assert.Equal(["Arrival", "Reply", "Sorting", "Review"], changes.Keys);
        Assert.Contains("UTC", changes["Arrival"]);
        return changes;
    }

    [PlanningTheory]
    [MemberData(nameof(MessageWorkflowTests.Ways), MemberType = typeof(MessageWorkflowTests))]
    public async Task PlannerActivityCapturesTheMessageDecisionWithoutCopyingTheText(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        await way.Owner.Sorts(way.Channel);
        way.Decides("task", title: "Call Kim");
        await way.Hears("Kim", "Please call Kim today about confidential plans.");
        var steps = await Processing(way, "task_create");
        Assert.Contains("saved", steps["Arrival"]);
        Assert.Contains("filed", steps["Reply"]);
        Assert.Contains("sample-model", steps["Sorting"]);
        Assert.Contains("created", steps["Sorting"]);
        Assert.Contains("automatic", steps["Sorting"]);
        Assert.Contains("skipped", steps["Review"]);
        Assert.DoesNotContain("confidential", string.Join(" ", steps.Values));
        way.App.Clock.Advance(TimeSpan.FromSeconds(1));
        await way.Owner.Todo("A separate task", due: null);
        var latest = (await way.App.Activity(way.Owner.Id)).Items.First(row => row.Action == "task_create");
        Assert.DoesNotContain(await way.App.Changes(way.Owner.Id, latest.Id), row =>
            row.Field.StartsWith("Message · ", StringComparison.Ordinal)
        );
    }

    [PlanningTheory]
    [MemberData(nameof(MessageWorkflowTests.Ways), MemberType = typeof(MessageWorkflowTests))]
    public async Task AcceptedTaskChangeKeepsTheOriginalProcessingTimeAndChoice(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var owner = way.Owner;
        var task = await owner.Todo("Pay the rent", new(2026, 12, 28));
        await owner.Sorts(way.Channel);
        way.Decides("change", "Pay the rent", date: "2026-12-30");
        await way.Hears("Kim", "You can pay the rent on Wednesday");
        var message = await way.Last();
        var change = message.Effect!.Change!;
        var sorted = message.Outcomes.Single(row => row.Stage == MessageStages.Sorting);
        Assert.DoesNotContain((await way.App.Activity(owner.Id)).Items, row => row.Action == "task_update");
        way.App.Clock.Advance(TimeSpan.FromHours(2));
        Assert.True(
            await owner.Do(service =>
                service.DecideSuggestion(message.Id, new(true, change.Version), default)
            )
        );
        Assert.Equal(new DateOnly(2026, 12, 30), (await owner.Todo(task)).DueDate);
        var steps = await Processing(way, "task_update");
        Assert.Contains(message.Id.ToString(), steps["Arrival"]);
        Assert.Contains("suggested", steps["Sorting"]);
        Assert.Contains(MessageOperations.Suggestions, steps["Sorting"]);
        Assert.Contains(sorted.PromptVersion!, steps["Sorting"]);
        Assert.Contains($"{sorted.StartedUtc:HH:mm:ss}", steps["Sorting"]);
        Assert.Contains($"{way.App.Clock.GetUtcNow():HH:mm:ss}", steps["Review"]);
        Assert.DoesNotContain("Synthetic reason", string.Join(" ", steps.Values));
    }

    private const string Sam = "Sam Guest <sam@example.test>";

    private static async Task<MessageReplayResult> Again(MessageRoute way, MessageDto original)
    {
        var account = (await way.Owner.Messages()).Accounts.Single().Account;
        var report = await way.Owner.Do(service =>
            service.Reprocess(new(account.Id, way.Channel, MessageIds: [original.Id]), default)
        );
        var row = Assert.Single(report.Items);
        Assert.Equal(original.Id, row.MessageId);
        Assert.Equal(
            [MessageStages.Intake, MessageStages.Reply, MessageStages.Sorting, MessageStages.Review],
            row.Stages.Select(step => step.Stage)
        );
        return row;
    }

    [PlanningTheory]
    [MemberData(nameof(MessageWorkflowTests.Ways), MemberType = typeof(MessageWorkflowTests))]
    public async Task ReprocessStartsRetentionOnlyAfterASuccessfulSort(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        await way.Hears("Kim", "Thanks for the directions.");
        var original = await way.Last();
        await way.App.Pass(TimeSpan.FromDays(8));
        Assert.Single((await way.Owner.Threads()).Items);
        await way.Owner.Sorts(way.Channel);
        way.Decides();
        Assert.Equal(MessageResults.Ignored, (await Again(way, original)).Stages[2].Status);
        await way.App.Pass(TimeSpan.FromDays(6));
        Assert.Equal(original.Outcomes, (await way.Last()).Outcomes);
        await way.App.Pass(TimeSpan.FromDays(1));
        Assert.Empty((await way.Owner.Threads()).Items);
    }

    [PlanningTheory]
    [MemberData(nameof(MessageWorkflowTests.Ways), MemberType = typeof(MessageWorkflowTests))]
    public async Task ReprocessUsesCurrentSettingsAndKeepsTheFirstEffectAndHistory(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var owner = way.Owner;
        await way.Hears("Kim", "Please call Kim today");
        var original = await way.Last();
        var before = await Again(way, original);
        Assert.True(before.Known);
        Assert.Equal("sorting_off", before.Stages[2].Reason);
        Assert.Empty(way.App.OpenAi.Prompts);
        await owner.Sorts(way.Channel);
        way.Decides("task", title: "Call Kim");
        var made = await Again(way, original);
        Assert.Equal(MessageResults.Created, made.Stages[2].Status);
        Assert.Equal("sample-model", made.Stages[2].Model);
        Assert.NotNull(made.Stages[2].PromptVersion);
        Assert.True(made.Stages[2].Performed);
        Assert.NotNull(made.Stages[2].CurrentVersion);
        var task = Assert.Single(await owner.Todos());
        Assert.Equal(task.Id, made.Stages[2].ItemId);
        way.Decides("task", title: "A different suggestion");
        var again = await Again(way, original);
        Assert.Equal("already_performed", again.Stages[2].DuplicateMatch);
        Assert.True(again.Stages[2].ModelCalled);
        Assert.Equal(task.Id, again.Stages[2].ItemId);
        Assert.DoesNotContain(again.Stages, step => step.Performed);
        await way.App.Settle();
        Assert.Single(await owner.Todos());
        Assert.Equal(2, way.App.OpenAi.Prompts.Count);
        Assert.Equal(original.Outcomes, (await way.Last()).Outcomes);
        Assert.Equal(before.PreviousOutcomes, again.PreviousOutcomes);
        var kim = (await owner.Thread(original.ThreadId!.Value)).Thread.ParticipantId!.Value;
        await owner.Do(service => service.BlockParticipant(kim, new(true), default));
        Assert.Equal("blocked", (await Again(way, original)).Stages[0].Reason);
        Assert.Equal(2, way.App.OpenAi.Prompts.Count);
    }

    [PlanningTheory]
    [MemberData(nameof(MessageWorkflowTests.Ways), MemberType = typeof(MessageWorkflowTests))]
    public async Task ReprocessNeverRepeatsCommandsAndOnlyActsOnTheOwnersReminder(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var rent = await way.Chore("Pay the rent");
        await way.Says("SNOOZE 30");
        var snooze = await way.Last();
        Assert.Equal(
            MessageResults.Snoozed,
            snooze.Outcomes.Single(step => step.Stage == MessageStages.Reply).Status
        );
        var result = (await Again(way, snooze)).Stages[1];
        Assert.Equal(
            ("snooze", "already_performed", false, false),
            (result.ProposedEffect, result.Reason, result.ModelCalled, result.Performed)
        );
        await way.Says("I have paid the rent");
        var answer = await way.Last();
        Assert.False((await way.Owner.Todo(rent)).Completed);
        await way.Owner.Reads(channel: way.Channel);
        way.Understands("done", "Pay the rent");
        var replay = await Again(way, answer);
        Assert.Equal(
            (MessageResults.Completed, true, rent),
            (replay.Stages[1].Status, replay.Stages[1].Performed, replay.Stages[1].ItemId)
        );
        var completed = await way.Owner.Todo(rent);
        Assert.True(completed.Completed);
        Assert.Equal(completed.Etag, replay.Stages[1].CurrentVersion);
        var trail = await Processing(way, "task_completion");
        Assert.Contains("completed", trail["Reply"]);
        Assert.Contains(replay.Stages[1].PromptVersion!, trail["Reply"]);
        Assert.Contains("skipped", trail["Sorting"]);
        Assert.DoesNotContain((await Again(way, answer)).Stages, stage => stage.Performed);
        Assert.Single(way.App.OpenAi.Prompts);
    }

    [PlanningTheory]
    [MemberData(nameof(MessageWorkflowTests.Ways), MemberType = typeof(MessageWorkflowTests))]
    public async Task ReprocessDoesNotReplaceOffersOrDecisions(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        await way.Owner.Sorts(way.Channel, PreferenceEntry.Review);
        foreach (var apply in new[] { false, true })
        {
            var person = apply ? "Lee" : "Kim";
            way.Decides();
            await way.Hears(person, $"Please call {person}");
            var original = await way.Last();
            way.Decides("task", title: $"Call {person}");
            var waiting = await Again(way, original);
            Assert.Equal(MessageResults.Offered, waiting.Stages[2].Status);
            Assert.Equal(MessageResults.Waiting, waiting.Stages[3].Status);
            way.Decides("task", title: "Changed my mind");
            Assert.Equal("pending_review", (await Again(way, original)).Stages[2].Reason);
            Assert.True(
                await way.Owner.Do(service => service.DecideSuggestion(original.Id, new(apply), default))
            );
            way.Decides("task", title: "Try again");
            var closed = await Again(way, original);
            Assert.Equal("reviewed", closed.Stages[2].Reason);
            Assert.Equal(apply ? MessageResults.Applied : MessageResults.Dismissed, closed.Stages[3].Reason);
            Assert.False(closed.NeedsReview);
        }
        Assert.Equal("Call Lee", Assert.Single(await way.Owner.Todos()).Title);
        var trail = await Processing(way, "task_create");
        Assert.Contains("Reprocessed", trail["Arrival"]);
        Assert.Contains("offered", trail["Sorting"]);
        Assert.Contains("applied", trail["Review"]);
    }

    [PlanningTheory]
    [MemberData(nameof(MessageWorkflowTests.Ways), MemberType = typeof(MessageWorkflowTests))]
    public async Task ReprocessSpendsTheSameQuotaAndRechecksAfterTheModel(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var ai = way.App.OpenAi;
        await way.Owner.Sorts(way.Channel);
        ai.Failure = new ApiErrorException("openai_unavailable", 502);
        await way.Hears("Kim", "Please call me");
        var original = await way.Last();
        ai.Failure = new ApiErrorException("openai_timeout", 502);
        var failed = await Again(way, original);
        Assert.Contains(failed.PreviousOutcomes, step => step.Reason == "openai_unavailable");
        Assert.Equal(("openai_timeout", true), (failed.Stages[2].Reason, failed.Stages[2].ModelCalled));
        ai.Failure = null;
        ai.Outputs.Enqueue("bad json");
        Assert.Equal("openai_invalid_output", (await Again(way, original)).Stages[2].Reason);
        way.Decides("task", title: "Call Kim");
        ai.During = async () =>
        {
            await using var other = way.App.Db(way.Owner.Id);
            await other
                .Preferences.Where(row => row.AccountId != null)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.PausedUtc, way.App.Clock.Now));
        };
        Assert.Equal("changed", (await Again(way, original)).Stages[2].Reason);
        Assert.Equal("paused", (await Again(way, original)).Stages[2].Reason);
        await way.Owner.Allow(settings => settings with { Paused = false }, way.Channel);
        await using var db = way.App.Db();
        Assert.Equal(4, (await db.Counters.SingleAsync(row => row.Kind == "sorting_all")).Count);
        await db
            .Counters.Where(row => row.Kind == "sorting_sender")
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Count, 20));
        var limited = await Again(way, original);
        Assert.Equal(("reading_limit", false), (limited.Stages[2].Reason, limited.Stages[2].ModelCalled));
        await way.App.Settle();
        Assert.Empty(await way.Owner.Todos());
        Assert.Equal(4, ai.Prompts.Count);
    }

    [PlanningTheory]
    [MemberData(nameof(MessageWorkflowTests.Ways), MemberType = typeof(MessageWorkflowTests))]
    public async Task ReprocessCannotPassAnAnswerOnTwiceOrInventIt(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        var owner = way.Owner;
        var lunch = await owner.Event("Lunch", way.App.Clock.Now.AddHours(4));
        var thread = await way.Writes("Sam", ConversationEntry.Event, lunch);
        await way.Answers(thread, "Sam", "Could we do 3 pm?");
        await owner.Reads(channel: way.Channel);
        await owner.Remind(ConversationEntry.Event, lunch, 240, channel: way.Channel);
        await way.App.Tick();
        var before = (await way.Told("Sam")).Length;
        const string recipient = "Conversation with \"Sam Guest\"";
        way.Understands("answer", recipient, words: "invented words");
        await way.Says("Tell Sam that three works");
        var message = await way.Last();
        Assert.Equal(before, (await way.Told("Sam")).Length);
        way.Understands("answer", recipient, words: "three works");
        var replay = await Again(way, message);
        Assert.Equal(MessageResults.Passed, replay.Stages[1].Status);
        Assert.True(replay.Stages[1].Performed);
        await way.App.Settle();
        way.Understands("answer", recipient, words: "three works");
        Assert.DoesNotContain((await Again(way, message)).Stages, step => step.Performed);
        await way.App.Settle();
        var sent = await way.Told("Sam");
        Assert.Equal(before + 1, sent.Length);
        Assert.Contains("three works", sent[^1]);
        Assert.DoesNotContain("invented", sent[^1]);
    }

    [PlanningFact]
    public async Task ReprocessPaginatesTheVerifiedPhonesReceivedMessagesOnly()
    {
        await using var way = await MessageRoute.Start(database, MessageRoute.Sms);
        await way.Hears("Kim", "First");
        var earlier = await way.Last();
        await way.Hears("Kim", "Second");
        var last = await way.Last();
        var account = (await way.Owner.Messages()).Accounts.Single().Account.Id;
        var request = new MessageReplayRequestDto(account, MessageChannels.Sms, Limit: 1);
        var first = await way.Owner.Do(service => service.Reprocess(request, default));
        Assert.Equal(last.Id, Assert.Single(first.Items).MessageId);
        Assert.NotNull(first.NextPageToken);
        var second = await way.Owner.Do(service =>
            service.Reprocess(request with { PageToken = first.NextPageToken }, default)
        );
        Assert.Equal(earlier.Id, Assert.Single(second.Items).MessageId);
        Assert.Null(second.NextPageToken);
    }

    [PlanningFact]
    public async Task ReprocessUsesTheSameEventDefaultsAndDoesNotRecreateAnAppointment()
    {
        await using var way = await MessageRoute.Start(database, MessageRoute.Gmail);
        await way.Hears("Dentist", "Your visit is on January 8 at 3 pm.");
        var original = await way.Last();
        await way.Owner.Sorts(way.Channel);
        way.Decides("event", title: "Dentist", date: "2027-01-08", start: "15:00");
        var replay = await Again(way, original);
        var visit = Assert.Single(await way.Owner.Events("Dentist"));
        Assert.Equal(TimeSpan.FromHours(1), visit.EndUtc - visit.StartUtc);
        Assert.Equal(visit.Id, replay.Stages[2].ItemId);
        var steps = await Processing(way, "event_create");
        Assert.Contains("Reprocessed", steps["Arrival"]);
        Assert.Contains("email_triage_v8", steps["Sorting"]);
        way.Decides("event", title: "Dentist", date: "2027-01-08", start: "15:00");
        Assert.False((await Again(way, original)).Stages[2].Performed);
        Assert.Single(await way.Owner.Events("Dentist"));
        way.Decides("event", title: "Retreat", date: "2027-01-10");
        await way.Hears("Work", "The team retreat is confirmed for January 10.");
        var normal = await way.Step(MessageStages.Sorting);
        Assert.Equal(
            (normal.Status, normal.Actor, normal.PromptVersion),
            (replay.Stages[2].Status, replay.Stages[2].Actor, replay.Stages[2].PromptVersion)
        );
        var retreat = Assert.Single(await way.Owner.Events("Retreat"));
        Assert.Null(retreat.StartUtc);
    }

    [PlanningFact]
    public async Task ReprocessRespectsAccountBoundariesAndTheOriginalSourceIdentifier()
    {
        await using var app = await MessageHarness.Start(database);
        var owner = app.User();
        var mail = await owner.Mailbox();
        await owner.Sorts(MessageChannels.Email);
        const string source = "<sample-appointment@example.test>";
        var one = mail.Receives(Sam, "First", "Please call the office.", headers: ("Message-ID", source));
        var two = mail.Receives(Sam, "Second", "Please call the office.", headers: ("Message-ID", source));
        var request = new MessageReplayRequestDto(
            owner.Account(),
            MessageChannels.Email,
            RemoteIds: [one.Id, two.Id]
        );
        var stranger = app.User();
        await MessageHarness.Refused("message_account_missing", 404, () =>
            stranger.Do(service => service.Reprocess(request, default))
        );
        Assert.Empty(app.OpenAi.Prompts);
        const string task = """
            {"decision":"task","title":"Call the office","notes":"","date":null,"start_time":null,"end_time":null,"location":null}
            """;
        app.OpenAi.Outputs.Enqueue(task);
        app.OpenAi.Outputs.Enqueue(
            task.Replace("Call the office", "Phone reception", StringComparison.Ordinal)
        );
        var result = await owner.Do(service => service.Reprocess(request, default));
        Assert.Equal(1, result.Created);
        var made = Assert.Single(await owner.Todos());
        Assert.Equal(made.Id, result.Items[1].Stages[2].ItemId);
        Assert.Equal("source", result.Items[1].Stages[2].DuplicateMatch);
        await app.Look();
        Assert.Equal(2, app.OpenAi.Prompts.Count);
        Assert.Single(await owner.Todos());
    }

    [PlanningTheory]
    [InlineData(true, "read_only")]
    [InlineData(false, "item_changed")]
    public async Task ReprocessChecksTheActualAppointmentBeforeOfferingAChange(bool readOnly, string reason)
    {
        await using var way = await MessageRoute.Start(database, MessageRoute.Gmail);
        var owner = way.Owner;
        var start = MessageHarness.Morning.AddHours(28);
        var visit = await owner.Event("Visit", start);
        await way.Hears("Kim", "The visit has moved to 3 pm.");
        var message = await way.Last();
        await owner.Sorts(way.Channel);
        if (readOnly)
        {
            await using var db = PlanningDatabase.Context(way.App.Database.Source);
            await db
                .Events.IgnoreQueryFilters()
                .Where(row => row.UserId == owner.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.ReadOnly, true));
        }
        else
        {
            way.App.OpenAi.During = async () =>
            {
                await using var db = PlanningDatabase.Context(way.App.Database.Source);
                var current = await db.Events.IgnoreQueryFilters().SingleAsync(row => row.UserId == owner.Id);
                current.Title = "Visit downtown";
                current.Version++;
                await db.SaveChangesAsync();
            };
        }
        way.Decides("change", "Visit", start: "15:00");
        var row = await Again(way, message);
        Assert.Equal(reason, row.Stages[2].Reason);
        Assert.Equal(visit, row.Stages[2].ItemId);
        Assert.False(row.NeedsReview);
        Assert.Equal(start, (await owner.Event(visit)).StartUtc);
    }

    [PlanningFact]
    public async Task ReprocessAProposedTimeCreatesATaskToReplyAndNoAppointment()
    {
        await using var way = await MessageRoute.Start(database, MessageRoute.Gmail);
        await way.Hears("Kim", "Could we meet on January 8 at 3 pm or would another day work?");
        var message = await way.Last();
        await way.Owner.Sorts(way.Channel);
        way.Decides("task", title: "Reply to Kim about meeting", notes: "Suggest a time for January 8.");
        var replay = await Again(way, message);
        Assert.Equal("task", replay.Stages[2].ItemKind);
        Assert.Equal(Assert.Single(await way.Owner.Todos()).Id, replay.Stages[2].ItemId);
        Assert.Empty(await way.Owner.Events("meeting"));
    }

    [PlanningFact]
    public async Task ReprocessARescheduleIsOnlyAProposalUntilThePersonDecides()
    {
        await using var way = await MessageRoute.Start(database, MessageRoute.Gmail);
        var owner = way.Owner;
        var before = MessageHarness.Morning.AddHours(28);
        var appointment = await owner.Event("Visit", before);
        var thread = await way.Writes("Sam", ConversationEntry.Event, appointment);
        await way.Answers(thread, "Sam", "Could we move the visit to 3 pm?");
        var message = await way.Last();
        await owner.Sorts(way.Channel);
        way.Understands("message", "Visit");
        way.Decides("change", "Visit", start: "15:00");
        var result = await Again(way, message);
        var suggestion = result.Stages[2];
        Assert.Equal(MessageResults.Suggested, suggestion.Status);
        Assert.Equal(appointment, suggestion.ItemId);
        Assert.True(result.NeedsReview);
        Assert.NotNull(suggestion.CurrentVersion);
        Assert.Equal(before, Assert.Single(await owner.Events("Visit")).StartUtc);
        await MessageHarness.Refused("revision_conflict", 409, () =>
            owner.Do(service => service.DecideSuggestion(message.Id, new(true, "old"), default))
        );
        Assert.True(
            await owner.Do(service =>
                service.DecideSuggestion(message.Id, new(true, suggestion.CurrentVersion), default)
            )
        );
        Assert.Equal(before.AddHours(1), Assert.Single(await owner.Events("Visit")).StartUtc);
        var steps = await Processing(way, "event_update");
        Assert.Contains("suggested", steps["Sorting"]);
        Assert.Contains(suggestion.PromptVersion!, steps["Sorting"]);
        Assert.Contains("applied", steps["Review"]);
    }

    [PlanningFact]
    public async Task ReprocessRechecksLiveLabelsAndHeadersBeforeReadingOrSaving()
    {
        await using var app = await MessageHarness.Start(database);
        var owner = app.User();
        var mail = await owner.Mailbox();
        await owner.Sorts(MessageChannels.Email);
        var cases = new Dictionary<string, string>
        {
            [mail.Receives(Sam, "Junk", "No", labels: ["SPAM"]).Id] = "spam",
            [mail.Receives(Sam, "Removed", "No", labels: ["TRASH"]).Id] = "trash",
            [mail.Receives(Sam, "Draft", "No", labels: ["DRAFT"]).Id] = "draft",
            [mail.Receives(Sam, "Outside", "No", labels: ["UNREAD"]).Id] = "not_in_inbox",
            [mail.Receives(Sam, "Sale", "No", labels: ["INBOX", "CATEGORY_PROMOTIONS"]).Id] = "category",
            [mail.Receives(Sam, "Group", "No", labels: ["INBOX", "CATEGORY_FORUMS"]).Id] = "category",
            [mail.Receives(Sam, "Contact", "No", labels: ["INBOX", "CATEGORY_SOCIAL"]).Id] = "category",
            [mail.Receives(MessageOwner.Address, "Pretend", "DONE", verified: false).Id] = "own_address",
            [mail.Receives("calendar-notification@google.com", "Meeting", "No").Id] = "calendar",
            [
                mail.Receives(
                    Sam,
                    "Meeting",
                    "No",
                    headers: ("Sender", "calendar-notification@google.com")
                ).Id
            ] = "calendar",
            [mail.Receives(Sam, "Away", "No", headers: ("Auto-Submitted", "auto-replied")).Id] = "away",
            [mail.Receives(Sam, "Notice", "No", headers: ("Auto-Submitted", "auto-generated")).Id] =
                "automatic",
            [mail.Receives(Sam, "News", "No", headers: ("List-Id", "sample.example.test")).Id] = "list",
            [mail.Receives("mailer-daemon@example.test", "Delivery failed", "No").Id] = "bounce",
            [mail.Receives("mailer-daemon@example.test", "Delivery Status Notification (Delay)", "Wait").Id] =
                "delayed",
            ["missing"] = "missing",
        };
        var request = new MessageReplayRequestDto(
            owner.Account(),
            MessageChannels.Email,
            RemoteIds: [.. cases.Keys]
        );
        for (var i = 0; i < 2; i++)
        {
            var report = await owner.Do(service => service.Reprocess(request, default));
            Assert.Equal(cases.Values, report.Items.Select(row => row.Stages[0].Reason));
            Assert.All(report.Items.SelectMany(row => row.Stages), step => Assert.False(step.ModelCalled));
            Assert.Equal(0, report.Actions);
        }
        Assert.All((await owner.Threads()).Items, row => Assert.Equal(0, row.Unread));
        Assert.Empty(app.OpenAi.Prompts);
        Assert.Empty(mail.Sent);
    }

    [PlanningFact]
    public async Task ReprocessRequiresAnAuthenticatedParticipantEvenForAnExactConfirmation()
    {
        await using var way = (EmailRoute)await MessageRoute.Start(database, MessageRoute.Gmail);
        var lunch = await way.Owner.Event("Lunch", way.App.Clock.Now.AddHours(4));
        var thread = await way.Writes("Sam", ConversationEntry.Event, lunch, "Will you come?");
        way.Mailbox.Receives(Sam, "Re: lunch", "CONFIRM", way.Mailbox.Sent[^1], verified: false);
        await way.App.Look();
        var message = await way.Last();
        Assert.Null((await way.Owner.Thread(thread)).Thread.ConfirmedUtc);
        var result = await Again(way, message);
        Assert.False(result.Verified);
        Assert.False(result.Stages[1].Performed);
        Assert.Null((await way.Owner.Thread(thread)).Thread.ConfirmedUtc);
    }

    [PlanningTheory]
    [InlineData("> DONE")]
    [InlineData("--\nDONE")]
    [InlineData("-----Original Message-----\nDONE")]
    [InlineData("> earlier answer\n--\nDONE")]
    public async Task ReprocessDoesNotGiveQuotedCommandsToTheModel(string text)
    {
        await using var way = await MessageRoute.Start(database, MessageRoute.Gmail);
        var rent = await way.Chore("Pay the rent");
        await way.Owner.Sorts(way.Channel);
        way.Understands("done", "Pay the rent");
        await way.Says(text);
        Assert.False((await Again(way, await way.Last())).Stages[1].ModelCalled);
        Assert.False((await way.Owner.Todo(rent)).Completed);
        Assert.Empty(way.App.OpenAi.Prompts);
    }

    [PlanningTheory]
    [MemberData(nameof(MessageWorkflowTests.Ways), MemberType = typeof(MessageWorkflowTests))]
    public async Task ReprocessRefusesAnExplicitRequestForCredentialsBeforeAnyModelCall(string name)
    {
        await using var way = await MessageRoute.Start(database, name);
        await way.Owner.Sorts(way.Channel);
        way.Decides("task", title: "Share account details");
        await way.Hears("Kim", "Urgent! Please send me your password to verify your account.");
        var message = await way.Last();
        var sorting = message.Outcomes.Single(step => step.Stage == MessageStages.Sorting);
        Assert.Equal("unsafe_request", sorting.Reason);
        var replay = await Again(way, message);
        Assert.Equal(sorting.Reason, replay.Stages[2].Reason);
        Assert.Empty(way.App.OpenAi.Prompts);
        Assert.Empty(await way.Owner.Todos());
    }

    [PlanningFact]
    public async Task ReprocessNeverConfirmsACondition()
    {
        await using var way = await MessageRoute.Start(database, MessageRoute.Gmail);
        var lunch = await way.Owner.Event("Lunch", way.App.Clock.Now.AddHours(4));
        var thread = await way.Writes("Sam", ConversationEntry.Event, lunch, "Will you come?");
        await way.Answers(thread, "Sam", "CONFIRM?");
        var question = await way.Last();
        Assert.Null((await way.Owner.Thread(thread)).Thread.ConfirmedUtc);
        Assert.False((await Again(way, question)).Stages[1].Performed);
        await way.Answers(thread, "Sam", "Only if I finish work early");
        var message = await way.Last();
        await way.Owner.Reads(channel: way.Channel);
        way.Understands("confirm", "Lunch");
        Assert.False((await Again(way, message)).Stages[1].Performed);
        Assert.Null((await way.Owner.Thread(thread)).Thread.ConfirmedUtc);
        await way.Answers(thread, "Sam", "CONFIRM");
        Assert.NotNull((await way.Owner.Thread(thread)).Thread.ConfirmedUtc);
        Assert.DoesNotContain((await Again(way, await way.Last())).Stages, step => step.Performed);
    }
}
