using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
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
    [PlanningFact]
    public async Task ActivityNamesTheAssistantOnlyForItsOwnCallsAndSearchFindsIt()
    {
        var user = Guid.NewGuid();
        PlanningDatabase.AddUser(database.Source!, user);
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(database.Source!)
            .AddSingleton(TimeProvider.System)
            .AddActivityBusiness()
            .AddSessionBusiness()
            .AddSingleton<ICurrentUser>(new TestUser(user) { Agent = "Muse" })
            .BuildServiceProvider();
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
}
