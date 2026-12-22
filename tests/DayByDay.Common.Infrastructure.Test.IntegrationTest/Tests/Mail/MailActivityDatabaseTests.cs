using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

// Mail sorting with the real activity log over a disposable database. The double in the other mail tests accepts
// any source, so only this one notices when sorting and the log disagree about the name.
[Collection("planning")]
public sealed class MailActivityDatabaseTests(PlanningDatabase database)
{
    // A creation changes something, so the list of changes must hold it. It says where the record came from and never
    // what it says.
    [PlanningFact]
    public async Task ACreationIsAChangeAndKeepsOnlyWhereItCameFrom()
    {
        var user = Guid.NewGuid();
        PlanningDatabase.AddUser(database.Source!, user);
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(database.Source!)
            .AddSingleton(TimeProvider.System)
            .AddActivityBusiness()
            .AddSessionBusiness()
            .AddSingleton<ICurrentUser>(new TestUser(user))
            .BuildServiceProvider();
        using var scope = services.CreateScope();
        var http = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var activity = scope.ServiceProvider.GetRequiredService<IActivityService>();
        var log = scope.ServiceProvider.GetRequiredService<IChangeLog>();
        http.HttpContext = new DefaultHttpContext();

        var entry = await activity.Start(
            "event_create",
            "primary",
            "Source: gmail: a1@example.test",
            default,
            "mail"
        );
        await log.Record(
            "event_create",
            "primary event=e1",
            new FieldChange("Source", null, "gmail: a1@example.test")
        );
        await activity.Finish(entry, "succeeded", "primary event=e1", "Event created from email.", default);
        // The browser opens no entry before the work, and a typed request has no source to name.
        http.HttpContext = new DefaultHttpContext();
        await log.Record("task_create", "list=l1 task=t1");

        var page = await activity.List(0, 10, null, null, null, null, default, changesOnly: true);
        Assert.Equal(["task_create", "event_create"], page.Items.Select(item => item.Action));
        Assert.All(page.Items, item => Assert.True(item.HasChanges));
        Assert.Equal(
            [new ActivityChangeDto("Source", null, "gmail: a1@example.test")],
            await Changes(activity, page.Items[1].Id)
        );
        Assert.Equal(
            [new ActivityChangeDto("Record", null, "Created")],
            await Changes(activity, page.Items[0].Id)
        );
        Assert.Equal("Task created.", page.Items[0].Outcome);

        // A batch is a change too. Its entry counts them, because the last comparison would pass for all of them.
        http.HttpContext = new DefaultHttpContext();
        var batch = await activity.Start("tasks_batch_update", "", "Plan the week.", default);
        await log.Record("task_update", "list=l1 task=t1", new FieldChange("Title", "One", "First"));
        await log.Record("task_update", "list=l1 task=t2", new FieldChange("Title", "Two", "Second"));
        await activity.Finish(batch, "succeeded", "", "Batch of 2: 2 succeeded, 0 failed.", default);
        Assert.Equal([new ActivityChangeDto("Batch", null, "2 changes")], await Changes(activity, batch));
        // A tool that changes the checklist of one task keeps what changed in it.
        http.HttpContext = new DefaultHttpContext();
        var item = await activity.Start("task_item_create", "task=t1", "Add a step.", default);
        await log.Record(
            "task_items_update",
            "list=l1 task=t1",
            new FieldChange("Items", null, "0 of 1 checked")
        );
        await activity.Finish(item, "succeeded", "task=t1", "Completed.", default);
        Assert.Equal([new ActivityChangeDto("Items", null, "0 of 1 checked")], await Changes(activity, item));
        // A call that changed nothing stays out of the list of changes.
        http.HttpContext = new DefaultHttpContext();
        var nothing = await activity.Start("tasks_batch_update", "", "Plan the week.", default);
        await activity.Finish(nothing, "succeeded", "", "Batch of 1: 0 succeeded, 1 failed.", default);
        Assert.Equal(
            4,
            (await activity.List(0, 10, null, null, null, null, default, changesOnly: true)).Items.Length
        );
    }

    private static async Task<ActivityChangeDto[]> Changes(IActivityService activity, Guid id)
    {
        var page = await activity.List(0, 10, null, null, null, id, default, includeChanges: true);
        return page.Items.Single(item => item.Id == id).Changes ?? [];
    }

    [PlanningFact]
    public async Task SortingRecordsItsWorkInTheActivityLogUnderTheMailSource()
    {
        var user = Guid.NewGuid();
        PlanningDatabase.AddUser(database.Source!, user);
        var clock = new MailClock(new DateTimeOffset(2026, 12, 18, 20, 0, 0, TimeSpan.Zero));
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(database.Source!)
            .AddSingleton<TimeProvider>(clock)
            .AddActivityBusiness()
            .AddSessionBusiness()
            .AddSingleton<ICurrentUser>(new TestUser(user))
            .BuildServiceProvider();
        using var scope = services.CreateScope();
        var activity = scope.ServiceProvider.GetRequiredService<IActivityService>();
        var gmail = new GmailFake();
        gmail.Messages["m1"] = GmailFake.Message("m1", "ana@example.test", "Lease", "Please send the lease.");
        var openai = new OpenAiFake();
        openai.Outputs.Enqueue(
            JsonSerializer.Serialize(
                new Dictionary<string, string?>
                {
                    ["decision"] = "task",
                    ["reason"] = "Synthetic reason.",
                    ["title"] = "Send Ana the lease",
                    ["notes"] = "Ana asked for the lease.",
                    ["preparation"] = null,
                    ["date"] = null,
                    ["start_time"] = null,
                    ["end_time"] = null,
                    ["location"] = null,
                }
            )
        );
        var planner = new PlannerFake();
        var triage = new MailTriage(
            openai,
            planner,
            planner,
            new OperationContext(new HttpContextAccessor()),
            activity,
            new MailStore(new MemoryDocuments(), user),
            clock
        );
        var access = new MailSession(
            new GoogleMail(gmail.CreateClient(""), new PushSettings().At(null)),
            "user@example.test",
            "fixture-token"
        );
        var settings = new MailState
        {
            TriageEnabled = true,
            TaskListId = "sample-list",
            Zone = "Etc/GMT+5",
        };

        Assert.Equal(TriageResult.Created, await triage.Handle(access, "m1", settings, default));

        var page = await activity.List(0, 10, null, null, "mail", null, default);
        var entry = Assert.Single(page.Items);
        Assert.Equal(("mail", "task_create", "succeeded"), (entry.Source, entry.Action, entry.Status));
        Assert.Equal("Task created from email.", entry.Outcome);
        Assert.Equal("Source: gmail: m1", entry.Detail);
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            activity.Start("task_create", "list=sample-list", "Synthetic.", default, source: "gmail")
        );
        Assert.Equal("invalid_activity_source", refused.Message);
    }
}
