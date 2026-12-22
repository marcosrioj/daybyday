using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Controllers;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class SyncEngineTests(PlanningDatabase database)
{
    private static SyncEngine Engine(PlanningHarness h) => h.Get<SyncEngine>();

    private static PlanningHarness Start(
        PlanningDatabase database,
        FakeGoogle google,
        SyncOptions? options = null
    ) => new(database.Source!, configure: services =>
        {
            services.AddOnly(google);
            if (options != null)
            {
                services.AddSingleton(options);
            }
        });

    private static async Task<TaskEntry> Task(PlanningHarness h, string title)
    {
        await using var db = h.Db();
        return await db
            .Tasks.AsNoTracking()
            .FirstAsync(row => row.UserId == h.User.UserId && row.Title == title);
    }

    private static async Task Edit(
        PlanningHarness h,
        string title,
        string newTitle,
        string? description = null
    )
    {
        var row = await Task(h, title);
        await h.Patches.Patch(
            row.Id.ToString("D"),
            new TaskPatchDto
            {
                Etag = "v" + row.Version,
                Title = newTitle,
                Description = description,
            },
            default
        );
    }

    private static async Task<SyncQueueEntry?> Queue(PlanningHarness h, Guid id)
    {
        await using var db = h.Db();
        return await db.SyncQueue.AsNoTracking().FirstOrDefaultAsync(row => row.RecordId == id);
    }

    [PlanningFact]
    public async Task ARunThatFindsNoGoogleAccountReadsAndPushesNothing()
    {
        var google = new FakeGoogle { Connected = false };
        using var h = Start(database, google);
        var report = await Engine(h).Run(default);
        Assert.False(report.Connected);
        Assert.Empty(google.Calls);
    }

    [PlanningFact]
    public async Task ALocalEditIsPushedOnceAndTheRecordMatchesGoogleAgain()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Water the plants");
        using var h = Start(database, google);
        Assert.Equal(0, (await Engine(h).Run(default)).Pushed);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Water the plants")).SyncState);

        await Edit(h, "Water the plants", "Water the garden");
        Assert.Equal(SyncStates.PendingPush, (await Task(h, "Water the garden")).SyncState);

        var report = await Engine(h).Run(default);
        Assert.Equal(1, report.Pushed);
        Assert.Equal("Water the garden", google.Tasks["t1"].Title);
        var row = await Task(h, "Water the garden");
        Assert.Equal(SyncStates.Synced, row.SyncState);
        Assert.Equal(google.Tasks["t1"].Etag, row.ExternalEtag);

        // Nothing is left to push, and the next run reads Google and sends nothing.
        google.Calls.Clear();
        Assert.Equal(0, (await Engine(h).Run(default)).Pushed);
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("push:"));
    }

    // An undo puts back what the record said, never where it is linked. An older link would push to a copy that has moved
    // on, or make a second one.
    [PlanningFact]
    public async Task AnUndoKeepsTheLinkToTheProvidersCopyAndPushesTheEarlierText()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var id = await h.Tasks.Create(new("@default", "Before", "", null, false), default);
        // The first version was saved before the task had a copy at the provider.
        await Engine(h).Run(default);
        var linked = await Task(h, "Before");
        Assert.NotNull(linked.ExternalId);
        await Edit(h, "Before", "After");
        await Engine(h).Run(default);
        var etag = (await Task(h, "After")).ExternalEtag;

        await h.Get<IRecordHistoryService>().Undo("task", id, null, default);
        var undone = await Task(h, "Before");
        Assert.Equal(
            ("google", linked.ExternalId, etag, SyncStates.PendingPush),
            (undone.Provider, undone.ExternalId, undone.ExternalEtag, undone.SyncState)
        );

        var run = await Engine(h).Run(default);
        Assert.Equal((1, 0), (run.Pushed, run.Conflicts));
        Assert.Equal("Before", Assert.Single(google.Tasks.Values).Title);
    }

    // Records linked to one account mean nothing to another. After a switch they stay here, are matched again with what
    // the new account holds and are created there when it holds no copy. Nothing is deleted on either side.
    [PlanningFact]
    public async Task ConnectingAnotherAccountMatchesTheRecordsAgainAndDeletesNothing()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Shared");
        google.AddTask("t2", "Only at the first");
        google.AddEvent("e1", "Meeting");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        Assert.Equal("t1", (await Task(h, "Shared")).ExternalId);

        var second = new[] { google.Tasks["t1"] };
        google.Tasks.Clear();
        google.Events.Clear();
        google.Subject = "account-2";
        google.AddTask("n1", second[0].Title);

        var run = await Engine(h).Run(default);
        Assert.Equal(0, run.Conflicts);
        var shared = await Task(h, "Shared");
        Assert.Equal(
            ("n1", SyncStates.Synced, null),
            (shared.ExternalId, shared.SyncState, shared.DeletedUtc)
        );
        var moved = await Task(h, "Only at the first");
        Assert.Equal((SyncStates.Synced, null), (moved.SyncState, moved.DeletedUtc));
        Assert.NotEqual("t2", moved.ExternalId);
        Assert.Equal("Only at the first", google.Tasks[moved.ExternalId!].Title);
        Assert.Equal("Meeting", Assert.Single(google.Events.Values).ToRemote().Title);
        await using var db = h.Db();
        Assert.Equal(2, await db.Tasks.CountAsync(row => row.UserId == h.User.UserId));
        Assert.Equal(
            "account-2",
            (
                await db.SyncCursors.SingleAsync(row =>
                    row.UserId == h.User.UserId && row.Name == SyncCursorEntry.Account
                )
            ).Value
        );

        // The next run finds everything in place.
        google.Calls.Clear();
        Assert.Equal(0, (await Engine(h).Run(default)).Pushed);
        Assert.Empty(google.Calls);
    }

    [PlanningFact]
    public async Task AnEditMadeWhileThePushWasRunningIsKeptAndPushedNext()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "First");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await Edit(h, "First", "Second");
        google.OnPush = _ => Edit(h, "Second", "Third").GetAwaiter().GetResult();

        await Engine(h).Run(default);
        Assert.Equal("Second", google.Tasks["t1"].Title);
        var waiting = await Task(h, "Third");
        Assert.Equal(SyncStates.PendingPush, waiting.SyncState);
        Assert.Equal(google.Tasks["t1"].Etag, waiting.ExternalEtag);

        google.OnPush = null;
        await Engine(h).Run(default);
        Assert.Equal("Third", google.Tasks["t1"].Title);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Third")).SyncState);
    }

    [PlanningFact]
    public async Task ADeletedRecordIsDeletedInGoogle()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Old errand");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        var row = await Task(h, "Old errand");
        await h.Tasks.Delete(row.Id.ToString("D"), "", "v" + row.Version, default);

        await Engine(h).Run(default);
        Assert.Empty(google.Tasks);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Old errand")).SyncState);
    }

    [PlanningFact]
    public async Task AFailedPushWaitsWithExponentialBackoffAndIsNeverDropped()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Errand");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await Edit(h, "Errand", "Errand, edited");
        var id = (await Task(h, "Errand, edited")).Id;
        google.Failures.Enqueue(new("provider_unavailable", 502));
        google.Failures.Enqueue(new("provider_busy", 503));

        var first = await Engine(h).Run(default);
        Assert.Equal(1, first.Retrying);
        var entry = (await Queue(h, id))!;
        Assert.Equal((1, "provider_unavailable"), (entry.Attempts, entry.LastError));
        Assert.Equal(h.Clock.Now + TimeSpan.FromSeconds(30), entry.NextAttemptUtc);
        Assert.Equal(SyncStates.PendingPush, (await Task(h, "Errand, edited")).SyncState);

        // Not due yet: the run reads Google and does not push.
        google.Calls.Clear();
        h.Clock.Advance(TimeSpan.FromSeconds(29));
        await Engine(h).Run(default);
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("push:"));

        h.Clock.Advance(TimeSpan.FromSeconds(2));
        await Engine(h).Run(default);
        entry = (await Queue(h, id))!;
        Assert.Equal((2, "provider_busy"), (entry.Attempts, entry.LastError));
        Assert.Equal(h.Clock.Now + TimeSpan.FromSeconds(60), entry.NextAttemptUtc);

        h.Clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(1, (await Engine(h).Run(default)).Pushed);
        Assert.Null(await Queue(h, id));
        Assert.Equal("Errand, edited", google.Tasks["t1"].Title);
    }

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(5, 480)]
    [InlineData(10, 15360)]
    [InlineData(40, 21600)]
    public void TheBackoffDoublesFromHalfAMinuteAndStopsAtSixHours(int attempts, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), ProviderSync.Backoff(attempts));

    [PlanningFact]
    public async Task ARecordChangedOnBothSidesIsNeverOverwrittenAndShowsBothVersions()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Report");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await Edit(h, "Report", "Report, mine");
        google.Edit("t1", "Report, Google's");

        var run = await Engine(h).Run(default);
        Assert.Equal(1, run.Conflicts);
        Assert.Equal(0, run.Pushed);
        var row = await Task(h, "Report, mine");
        Assert.Equal(SyncStates.Conflict, row.SyncState);
        Assert.Equal("Report, Google's", google.Tasks["t1"].Title);

        var conflict = Assert.Single((await Engine(h).Conflicts(default)));
        Assert.Equal(
            ("task", row.Id.ToString("D"), SyncQueues.BothSides),
            (conflict.Kind, conflict.Id, conflict.Reason)
        );
        Assert.Equal("Report, mine", conflict.Local!.Value.GetProperty("title").GetString());
        Assert.Equal("Report, Google's", conflict.Remote!.Value.GetProperty("title").GetString());

        // Later runs leave it alone, and a further local edit keeps the state.
        await Engine(h).Run(default);
        Assert.Equal(SyncStates.Conflict, (await Task(h, "Report, mine")).SyncState);
        Assert.Equal("Report, Google's", google.Tasks["t1"].Title);
        var status = await h.Get<IPlanningSyncService>().Status(default);
        Assert.Equal(1, status.Conflict);
    }

    [PlanningFact]
    public async Task KeepingMineAfterAConflictPushesTheLocalVersion()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Report");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await Edit(h, "Report", "Report, mine");
        google.Edit("t1", "Report, Google's");
        await Engine(h).Run(default);
        var id = (await Task(h, "Report, mine")).Id.ToString("D");

        Assert.True(await Engine(h).Resolve("task", id, "mine", default));
        Assert.Empty(await Engine(h).Conflicts(default));
        await Engine(h).Run(default);

        Assert.Equal("Report, mine", google.Tasks["t1"].Title);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Report, mine")).SyncState);
    }

    [PlanningFact]
    public async Task KeepingGooglesVersionReplacesTheRecordAndLeavesTheLocalOneInItsHistory()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Report", description: "Original text");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await Edit(h, "Report", "Report, mine", "My longer notes");
        google.Edit("t1", "Report, Google's");
        await Engine(h).Run(default);
        var id = (await Task(h, "Report, mine")).Id.ToString("D");

        Assert.True(await Engine(h).Resolve("task", id, "theirs", default));
        await Engine(h).Run(default);

        var row = await Task(h, "Report, Google's");
        Assert.Equal(SyncStates.Synced, row.SyncState);
        Assert.Equal("Original text", row.Description);
        var steps = await h.Get<IRecordHistoryService>().List("task", id, 0, 20, default);
        Assert.Contains(steps.Versions, step => step.Operation == "sync");

        // The local version comes back with an undo.
        await h.Get<IRecordHistoryService>().Undo("task", id, null, default);
        var back = await Task(h, "Report, mine");
        Assert.Equal("My longer notes", back.Description);
    }

    [PlanningFact]
    public async Task ARecordThatGoogleDeletedIsAConflictAndEitherChoiceIsSafe()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Gone");
        google.AddTask("t2", "Also gone");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await Edit(h, "Gone", "Gone, edited");
        await Edit(h, "Also gone", "Also gone, edited");
        google.Tasks.Clear();

        var run = await Engine(h).Run(default);
        Assert.Equal(2, run.Conflicts);
        var conflicts = await Engine(h).Conflicts(default);
        Assert.All(conflicts, item => Assert.Null(item.Remote));
        Assert.All(conflicts, item => Assert.Equal("task_missing", item.Reason));

        var mine = (await Task(h, "Gone, edited")).Id.ToString("D");
        var theirs = (await Task(h, "Also gone, edited")).Id.ToString("D");
        await Engine(h).Resolve("task", mine, "mine", default);
        await Engine(h).Resolve("task", theirs, "theirs", default);

        // Mine keeps the record with no Google link, which a run creates again. Google's removes it here.
        var kept = await Task(h, "Gone, edited");
        Assert.Equal((SyncStates.LocalOnly, null), (kept.SyncState, kept.ExternalId));
        Assert.NotNull((await Task(h, "Also gone, edited")).DeletedUtc);
        Assert.Equal(1, (await Engine(h).Run(default)).Pushed);
        var again = await Task(h, "Gone, edited");
        Assert.Equal(SyncStates.Synced, again.SyncState);
        Assert.Equal("Gone, edited", google.Tasks[again.ExternalId!].Title);
        Assert.Single(google.Tasks);
    }

    [PlanningFact]
    public async Task ResolvingNeedsAKnownChoiceAndAnExistingConflict()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var bad = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Engine(h).Resolve("task", Guid.NewGuid().ToString("D"), "both", default)
        );
        Assert.Equal("invalid_sync_resolution", bad.Message);
        var none = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Engine(h).Resolve("task", Guid.NewGuid().ToString("D"), "mine", default)
        );
        Assert.Equal(("sync_conflict_missing", 404), (none.Message, none.Status));
    }

    [PlanningFact]
    public async Task ALongDescriptionIsPushedShortenedAndTheFullTextStaysHere()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Essay");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        var text = string.Concat(Enumerable.Repeat("0123456789", 900));
        await Edit(h, "Essay", "Essay", text);

        var run = await Engine(h).Run(default);
        Assert.Equal((1, 1), (run.Pushed, run.Truncated));
        Assert.Equal(8192, google.Tasks["t1"].Description.Length);
        var row = await Task(h, "Essay");
        Assert.Equal((text, true), (row.Description, row.PushTruncated));
        Assert.Equal(1, (await h.Get<IPlanningSyncService>().Status(default)).Truncated);

        // A change made in Google afterwards does not replace the full text with the shortened one.
        google.Edit("t1", "Essay, retitled");
        await Engine(h).Run(default);
        var after = await Task(h, "Essay, retitled");
        Assert.Equal((text, true), (after.Description, after.PushTruncated));

        // An edit of the description in Google replaces it, because that text is no longer the shortened copy.
        google.Edit("t1", "Essay, retitled", "Rewritten in Google");
        await Engine(h).Run(default);
        var rewritten = await Task(h, "Essay, retitled");
        Assert.Equal(("Rewritten in Google", false), (rewritten.Description, rewritten.PushTruncated));
    }

    [Fact]
    public void ShorteningNeverSplitsASurrogatePair()
    {
        var text = new string('a', 8191) + "😀😀";
        var shortened = SyncQueues.Shorten(text, 8192, out var truncated);
        Assert.True(truncated);
        Assert.Equal(8191, shortened.Length);
        Assert.Equal("short", SyncQueues.Shorten("short", 8192, out var no));
        Assert.False(no);
    }

    [PlanningFact]
    public async Task AnEventEditIsPushedAndAConflictingOneIsKept()
    {
        var google = new FakeGoogle();
        google.AddEvent("e1", "Dentist");
        google.AddEvent("e2", "Haircut");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        EventEntry Row(string title)
        {
            using var db = h.Db();
            return db.Events.AsNoTracking().First(row => row.UserId == h.User.UserId && row.Title == title);
        }
        var dentist = Row("Dentist");
        var haircut = Row("Haircut");
        await h.Calendar.Update(
            dentist.Id.ToString("D"),
            new(
                "v" + dentist.Version,
                dentist.Id.ToString("D"),
                "Dentist, moved",
                "",
                "UTC",
                DateOnly.FromDateTime(dentist.StartUtc!.Value.UtcDateTime),
                null,
                dentist.StartUtc,
                dentist.EndUtc
            ),
            default
        );
        await h.Calendar.Update(
            haircut.Id.ToString("D"),
            new(
                "v" + haircut.Version,
                haircut.Id.ToString("D"),
                "Haircut, moved",
                "",
                "UTC",
                DateOnly.FromDateTime(haircut.StartUtc!.Value.UtcDateTime),
                null,
                haircut.StartUtc,
                haircut.EndUtc
            ),
            default
        );
        google.Events["e2"] = google.Events["e2"] with
        {
            Summary = "Haircut, Google's",
            Etag = google.NextEtag(),
        };

        var run = await Engine(h).Run(default);
        Assert.Equal((1, 1), (run.Pushed, run.Conflicts));
        Assert.Equal("Dentist, moved", google.Events["e1"].Summary);
        Assert.Equal(SyncStates.Synced, Row("Dentist, moved").SyncState);
        Assert.Equal(SyncStates.Conflict, Row("Haircut, moved").SyncState);
        Assert.Equal("Haircut, Google's", google.Events["e2"].Summary);
    }

    [PlanningFact]
    public async Task AListRenameAndANewListArePushed()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "In a list", "list-b");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        var lists = h.Get<ITaskListService>();
        Guid Id(string title)
        {
            using var db = h.Db();
            return db.TaskLists.First(row => row.UserId == h.User.UserId && row.Title == title).Id;
        }
        await lists.Rename(Id("Work").ToString("D"), "Office", default);
        await lists.Create("Local only", default);

        var run = await Engine(h).Run(default);
        Assert.Equal(2, run.Pushed);
        Assert.Equal("Office", google.Lists["list-b"]);
        Assert.Contains("Local only", google.Lists.Values);
        Assert.Equal(["list:Local only"], google.Created);
    }

    [PlanningFact]
    public async Task ASignInThatExpiresMidRunLeavesTheRestWaiting()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "One");
        google.AddTask("t2", "Two");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await Edit(h, "One", "One, edited");
        await Edit(h, "Two", "Two, edited");
        google.Failures.Enqueue(new("provider_reconnect", 503));

        var run = await Engine(h).Run(default);
        Assert.Equal(0, run.Pushed);
        Assert.Contains(run.Notes, note => note.Contains("sign in again"));
        Assert.Equal(2, (await h.Get<IPlanningSyncService>().Status(default)).PendingPush);
        Assert.Equal(2, (await Engine(h).Run(default)).Pushed);
    }

    [PlanningFact]
    public async Task APermanentRefusalBecomesAConflictInsteadOfRetryingForever()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Assigned elsewhere");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await Edit(h, "Assigned elsewhere", "Assigned elsewhere, edited");
        google.Failures.Enqueue(new("task_read_only"));

        var run = await Engine(h).Run(default);
        Assert.Equal((0, 1), (run.Retrying, run.Conflicts));
        var conflict = Assert.Single(await Engine(h).Conflicts(default));
        Assert.Equal("task_read_only", conflict.Reason);
        Assert.NotNull(conflict.Remote);
    }

    [PlanningFact]
    public async Task AWatchChannelIsCreatedWithAHashedSecretRenewedAndUsedToAskForAPull()
    {
        var google = new FakeGoogle();
        using var h = Start(
            database,
            google,
            new SyncOptions { WebhookUrl = "https://sync.example.test/api/planning/sync/notify" }
        );
        await Engine(h).Run(default);
        var (channel, address, token) = Assert.Single(google.Watches);
        Assert.Equal("https://sync.example.test/api/planning/sync/notify", address);
        await using (var db = h.Db())
        {
            var stored = await db.SyncChannels.AsNoTracking().SingleAsync();
            Assert.Equal(channel, stored.Id);
            Assert.Equal(SyncEngine.Hash(token), stored.TokenHash);
            Assert.DoesNotContain(token, stored.TokenHash);
        }

        // Nothing is due right after a run, a notification makes a pull due and a wrong token changes nothing.
        Assert.False(await Engine(h).Due(default));
        Assert.False(await Engine(h).Notify(channel, "wrong", "exists", default));
        Assert.False(await Engine(h).Notify(Guid.NewGuid(), token, "exists", default));
        Assert.False(await Engine(h).Due(default));
        h.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.True(await Engine(h).Notify(channel, token, "sync", default));
        Assert.False(await Engine(h).Due(default));
        Assert.True(await Engine(h).Notify(channel, token, "exists", default));
        Assert.True(await Engine(h).Due(default));
        await Engine(h).Run(default);
        Assert.False(await Engine(h).Due(default));

        // A channel is renewed a day before it ends, and the old one is stopped.
        h.Clock.Advance(TimeSpan.FromDays(6) + TimeSpan.FromHours(2));
        google.ChannelEnds = h.Clock.Now + TimeSpan.FromDays(7);
        await Engine(h).Run(default);
        Assert.Equal(2, google.Watches.Count);
        Assert.Equal([channel], google.Stopped);
        await using var after = h.Db();
        Assert.Single(await after.SyncChannels.ToArrayAsync());
    }

    [PlanningFact]
    public async Task APullIsDueAfterThePollIntervalAndWhenAPushIsWaiting()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Poll");
        using var h = Start(database, google, new SyncOptions { PollInterval = TimeSpan.FromMinutes(10) });
        Assert.True(await Engine(h).Due(default));
        await Engine(h).Run(default);
        Assert.False(await Engine(h).Due(default));
        h.Clock.Advance(TimeSpan.FromMinutes(9));
        Assert.False(await Engine(h).Due(default));
        await Edit(h, "Poll", "Poll, edited");
        Assert.True(await Engine(h).Due(default));
        await Engine(h).Run(default);
        h.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.True(await Engine(h).Due(default));
    }

    [PlanningFact]
    public async Task APullOfARecordThatWaitedToBePulledTakesGoogleSCopyAndKeepsTheOldOneInHistory()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Before restore");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await using (var db = h.Db())
        {
            // What a restore leaves behind: every record that matched Google waits to be compared with it.
            await db.Tasks.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.SyncState, SyncStates.PendingPull)
            );
        }
        var id = (await Task(h, "Before restore")).Id.ToString("D");

        // Google did not change: the record just matches again, and nothing is written to its history.
        await Engine(h).Run(default);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Before restore")).SyncState);

        await using (var db = h.Db())
        {
            await db.Tasks.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.SyncState, SyncStates.PendingPull)
            );
        }
        google.Edit("t1", "Changed while the backup was old");
        await Engine(h).Run(default);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Changed while the backup was old")).SyncState);
        var steps = await h.Get<IRecordHistoryService>().List("task", id, 0, 20, default);
        Assert.Single(steps.Versions, step => step.Operation == "sync");
    }

    [PlanningFact]
    public async Task TheNotificationRouteReadsGooglesHeadersAndRefusesAnythingElse()
    {
        var google = new FakeGoogle();
        using var h = Start(
            database,
            google,
            new SyncOptions { WebhookUrl = "https://sync.example.test/api/planning/sync/notify" }
        );
        await Engine(h).Run(default);
        var (channel, _, token) = Assert.Single(google.Watches);
        SyncController Controller(string? id, string? secret, string state = "exists")
        {
            var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            if (id != null)
            {
                context.Request.Headers["X-Goog-Channel-ID"] = id;
            }
            if (secret != null)
            {
                context.Request.Headers["X-Goog-Channel-Token"] = secret;
            }
            context.Request.Headers["X-Goog-Resource-State"] = state;
            return new(h.Get<IPlanningSyncService>()) { ControllerContext = new() { HttpContext = context } };
        }

        Assert.True(await Controller(channel.ToString("D"), token).Notify(default));
        foreach (
            var bad in new[]
            {
                Controller(null, token),
                Controller("not-a-guid", token),
                Controller(channel.ToString("D"), null),
                Controller(channel.ToString("D"), "wrong"),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => bad.Notify(default));
            Assert.Equal(("invalid_sync_channel", 401), (error.Message, error.Status));
        }
    }
}
