using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Memory.Business.Question.Abstractions;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Models.Memory.Dtos.Question;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.Overview.Abstractions;
using DayByDay.Planning.Business.Overview.BusinessRules;
using DayByDay.Planning.Business.Overview.Extensions;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Overview;

// The change feed over the real task and event services and a real PostgreSQL database. Questions, email and the
// activity log are doubles, so the feed can only learn about tasks and events from their own state.
[Collection("planning")]
public sealed class ChangeFeedDatabaseTests(PlanningDatabase database)
{
    private static readonly string[] Everything = ["tasks", "events", "questions", "email", "activity"];
    private static readonly DateOnly Day = new(2026, 12, 21);

    [PlanningFact]
    public async Task EveryEditCompletionDeletionAndCreationAppearsOnceWithTheRightKind()
    {
        var clock = new TestClock(new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
        var questions = Stub<IQuestionService>.Create();
        var email = Stub<IMailboxService>.Create();
        var activity = Stub<IActivityService>.Create();
        questions.Stub.Answers["List"] = _ => Task.FromResult(new QuestionPageDto([], false, 0));
        email.Stub.Answers["Find"] = _ => Task.FromResult(Array.Empty<EmailFindDto>());
        activity.Stub.Answers["List"] = _ => Task.FromResult(new ActivityPageDto([], false, 0));
        await using var services = new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton<ICurrentUser>(new TestUser(Guid.NewGuid()))
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IChangeLog>(new PlanningChangeLog())
            .AddSingleton(questions.Service)
            .AddSingleton(email.Service)
            .AddSingleton(activity.Service)
            .AddTaskItemBusiness()
            .AddOverviewBusiness()
            .BuildServiceProvider();
        using var scope = services.CreateScope();
        var tasks = scope.ServiceProvider.GetRequiredService<ITasksService>();
        var patches = scope.ServiceProvider.GetRequiredService<ITaskPatchService>();
        var events = scope.ServiceProvider.GetRequiredService<ICalendarService>();
        var overview = scope.ServiceProvider.GetRequiredService<IOverviewService>();
        var none = CancellationToken.None;

        // One task and one event exist before the cursor and are only touched afterwards.
        var oldTask = await tasks.Find(
            await tasks.Create(new("@default", "Old task", "", Day, false), none),
            none
        );
        var oldEvent = await events.Create(
            new(Guid.NewGuid().ToString("N"), "Old event", "", "UTC", DueDate: Day),
            none
        );
        clock.Advance(TimeSpan.FromMinutes(10));
        var since = clock.Now;
        clock.Advance(TimeSpan.FromMinutes(1));

        var edited = await tasks.Find(
            await tasks.Create(new("@default", "Edited task", "", Day, false), none),
            none
        );
        await tasks.Update(
            edited.Id,
            new(edited.Etag, edited.ListId, "Edited task, renamed", "", Day, false),
            none
        );
        var finished = await tasks.Find(
            await tasks.Create(new("@default", "Finished task", "", Day, false), none),
            none
        );
        clock.Advance(TimeSpan.FromMinutes(1));
        await tasks.SetCompletion(finished.Id, new(finished.Etag, finished.ListId, Day, true), none);
        var removed = await tasks.Find(
            await tasks.Create(new("@default", "Removed task", "", Day, false), none),
            none
        );
        clock.Advance(TimeSpan.FromMinutes(1));
        await tasks.Delete(removed.Id, removed.ListId, removed.Etag, none);
        // A patch is how MCP edits a task. It reaches the same row and the same feed.
        var viaPatch = new DayByDay.Models.Planning.Dtos.Planner.TaskPatchDto
        {
            Etag = oldTask.Etag,
            Title = "Old task, patched",
        };
        await patches.Patch(oldTask.Id, viaPatch, none);

        var madeEvent = await events.Create(
            new(Guid.NewGuid().ToString("N"), "New event", "", "UTC", DueDate: Day),
            none
        );
        var editedEvent = await events.Get(oldEvent, none);
        await events.Update(
            oldEvent,
            new(editedEvent.Etag, oldEvent, "Old event, moved", "", "UTC", DueDate: Day.AddDays(1)),
            none
        );
        var goneEvent = await events.Create(
            new(Guid.NewGuid().ToString("N"), "Gone event", "", "UTC", DueDate: Day),
            none
        );
        await events.Delete(goneEvent, (await events.Get(goneEvent, none)).Etag, none);
        clock.Advance(TimeSpan.FromMinutes(1));

        var feed = await overview.Changes(new(ChangeCursor.Issue(since), Everything), none);

        ChangeDtoView View(string type, string id) =>
            new(
                feed.Changes.Where(change => change.Type == type && change.Id == id)
                    .Select(change => change.Kind)
                    .ToArray()
            );
        Assert.Equal(["created"], View("tasks", edited.Id).Kinds);
        Assert.Equal(["completed"], View("tasks", finished.Id).Kinds);
        Assert.Equal(["deleted"], View("tasks", removed.Id).Kinds);
        Assert.Equal(["updated"], View("tasks", oldTask.Id).Kinds);
        Assert.Equal(["created"], View("events", madeEvent).Kinds);
        Assert.Equal(["updated"], View("events", oldEvent).Kinds);
        Assert.Equal(["deleted"], View("events", goneEvent).Kinds);
        Assert.Equal(
            feed.Changes.Select(change => (change.Type, change.Id)).Distinct().Count(),
            feed.Changes.Length
        );
        Assert.Equal(7, feed.Changes.Length);
        Assert.False(feed.Initial);
    }

    private sealed record ChangeDtoView(string[] Kinds);
}
