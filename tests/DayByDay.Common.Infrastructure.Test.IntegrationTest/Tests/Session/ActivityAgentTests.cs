using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

[Collection("planning")]
public sealed class ActivityAgentTests(PlanningDatabase database)
{
    private ServiceProvider Services()
    {
        var user = Guid.NewGuid();
        PlanningDatabase.AddUser(database.Source!, user);
        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(database.Source!)
            .AddSingleton(TimeProvider.System)
            .AddActivityBusiness()
            .AddSessionBusiness()
            .AddSingleton<ICurrentUser>(new TestUser(user) { Agent = "Muse" })
            .BuildServiceProvider();
    }

    [PlanningFact]
    public async Task ActivityNamesTheAssistantOnlyForItsOwnCallsAndSearchFindsIt()
    {
        await using var services = Services();
        using var scope = services.CreateScope();
        var activity = scope.ServiceProvider.GetRequiredService<IActivityService>();
        var called = await activity.Start("task_create", "", "Synthetic call.", default);
        var sorted = await activity.Start("task_create", "", "Synthetic email.", default, "mail");

        var all = (await activity.List(0, 25, null, null, null, null, default)).Items;
        Assert.Equal("Muse", all.Single(row => row.Id == called).Agent);
        Assert.Null(all.Single(row => row.Id == sorted).Agent);

        var found = await activity.List(0, 25, null, null, null, null, default, search: "muse");
        Assert.Equal(called, Assert.Single(found.Items).Id);
    }

    [PlanningFact]
    public async Task AFilterThatIsRefusedIsNamedWithWhatItAllows()
    {
        await using var services = Services();
        using var scope = services.CreateScope();
        var activity = scope.ServiceProvider.GetRequiredService<IActivityService>();
        async Task Refused(string field, string rule, Task<ActivityPageDto> list)
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => list);
            Assert.Equal(("invalid_activity_filter", field), (error.Message, error.Details!["field"]));
            Assert.Contains(rule, (string)error.Details["reason"]!);
        }

        await Refused("offset", "0 or more", activity.List(-1, 25, null, null, null, null, default));
        await Refused("limit", "1 to 100", activity.List(0, 101, null, null, null, null, default));
        await Refused("status", "cancelled", activity.List(0, 25, "done", null, null, null, default));
        await Refused("action", "tool name", activity.List(0, 25, null, "", null, null, default));
        await Refused("source", "mcp, web", activity.List(0, 25, null, null, "api", null, default));
        await Refused("interactionId", "ID", activity.List(0, 25, null, null, null, Guid.Empty, default));
        await Refused("target", "2048", activity.List(0, 25, null, null, null, null, default, target: ""));
        await Refused(
            "search",
            "at most 100",
            activity.List(0, 25, null, null, null, null, default, search: new string('a', 101))
        );
    }
}
