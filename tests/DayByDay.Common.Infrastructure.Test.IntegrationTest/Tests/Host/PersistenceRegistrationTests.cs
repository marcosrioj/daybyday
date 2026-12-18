using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Automation.Common.Persistence.Extensions;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class PersistenceRegistrationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AutomationAndPlanningShareOneConnectionPerScopeInEitherOrder(bool planningFirst)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_ => NpgsqlDataSource.Create("Host=localhost;Database=registration"));
        if (planningFirst)
        {
            services.AddPlanningPersistence().AddAutomationPersistence();
        }
        else
        {
            services.AddAutomationPersistence().AddPlanningPersistence();
        }

        Assert.Single(services, registration => registration.ServiceType == typeof(NpgsqlConnection));
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        var connection = first.ServiceProvider.GetRequiredService<NpgsqlConnection>();
        Assert.Same(
            connection,
            first.ServiceProvider.GetRequiredService<AutomationDbContext>().Database.GetDbConnection()
        );
        Assert.Same(
            connection,
            first.ServiceProvider.GetRequiredService<PlanningDbContext>().Database.GetDbConnection()
        );
        Assert.NotSame(connection, second.ServiceProvider.GetRequiredService<NpgsqlConnection>());
    }
}
