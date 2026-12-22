using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

// Mail sorting with the real activity log over a disposable database. The double in the other mail tests accepts
// any source, so only this one notices when sorting and the log disagree about the name.
[Collection("planning")]
public sealed class MailActivityDatabaseTests(PlanningDatabase database)
{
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

        Assert.Equal(
            TriageResult.Created,
            await triage.Handle(access, "m1", settings, "sample-model", default)
        );

        var page = await activity.List(0, 10, null, null, "mail", null, default);
        var entry = Assert.Single(page.Items);
        Assert.Equal(("mail", "task_create", "succeeded"), (entry.Source, entry.Action, entry.Status));
        Assert.Equal("Task created from email.", entry.Outcome);
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            activity.Start("task_create", "list=sample-list", "Synthetic.", default, source: "gmail")
        );
        Assert.Equal("invalid_activity_source", refused.Message);
    }
}
