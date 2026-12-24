using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Activity.Service;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Activity;

// The keys of MCP creates on a database. McpTransportTests covers what an assistant sees.
[Collection("planning")]
public sealed class IdempotencyKeyTests : IDisposable
{
    private const string Action = "task_create";
    private const string Hash = "sample-digest";
    private readonly PlanningDatabase database;
    private readonly TestUser user = new(Guid.NewGuid());
    private readonly TestClock clock = new(new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
    private readonly ServiceProvider? services;

    public IdempotencyKeyTests(PlanningDatabase database)
    {
        this.database = database;
        if (database.Source is not { } source)
        {
            return;
        }
        PlanningDatabase.AddUser(source, user.UserId);
        services = new ServiceCollection()
            .AddSingleton(source)
            .AddSingleton<ICurrentUser>(user)
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IUserKeys>(TestKeys.Stored(source))
            .AddSecurityPersistence()
            .AddMediatR(config => config.RegisterServicesFromAssemblyContaining<McpIdempotencyService>())
            .AddTransient<IMcpIdempotencyService, McpIdempotencyService>()
            .BuildServiceProvider();
    }

    private IMcpIdempotencyService Keys =>
        services!.CreateScope().ServiceProvider.GetRequiredService<IMcpIdempotencyService>();

    private Task<string?> Reserve(string key, string action = Action, string hash = Hash) =>
        Keys.Reserve(key, action, hash, default);

    private async Task Refused(string code, string key, string action = Action, string hash = Hash)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => Reserve(key, action, hash));
        Assert.Equal((code, 409), (error.Message, error.Status));
    }

    [PlanningFact]
    public async Task ACallRunsOnceAndARetryGetsItsReply()
    {
        Assert.Null(await Reserve("one"));
        // The first call has not answered yet, so nobody knows whether it wrote.
        await Refused("idempotency_key_pending", "one");
        Assert.True(await Keys.Complete("one", "the reply", default));
        Assert.Equal("the reply", await Reserve("one"));

        // The key stands for that request only, and a refusal leaves it as it was.
        await Refused("idempotency_key_reused", "one", hash: "another-digest");
        await Refused("idempotency_key_reused", "one", action: "event_create");
        Assert.Equal("the reply", await Reserve("one"));
    }

    [PlanningFact]
    public async Task OnlyACallThatChangedNothingFreesItsKey()
    {
        Assert.Null(await Reserve("free"));
        Assert.True(await Keys.Abandon("free", default));
        Assert.Null(await Reserve("free"));
        await Keys.Complete("free", "the reply", default);
        Assert.False(await Keys.Abandon("free", default));
        Assert.Equal("the reply", await Reserve("free"));
        Assert.False(await Keys.Complete("never-reserved", "nothing", default));
    }

    [PlanningFact]
    public async Task TwoCallsAtTheSameMomentRunOnce()
    {
        var results = await Task.WhenAll(
            Enumerable
                .Range(0, 8)
                .Select(async _ =>
                {
                    try
                    {
                        return await Reserve("race") == null;
                    }
                    catch (ApiErrorException error) when (error.Message == "idempotency_key_pending")
                    {
                        return false;
                    }
                })
        );
        Assert.Single(results, ran => ran);
    }

    [PlanningFact]
    public async Task EachUserHasTheirOwnKeys()
    {
        var first = user.UserId;
        await Reserve("shared");
        await Keys.Complete("shared", "private reply", default);
        var second = Guid.NewGuid();
        PlanningDatabase.AddUser(database.Source!, second);
        user.UserId = second;
        Assert.Null(await Reserve("shared", hash: "another-digest"));
        Assert.True(await Keys.Abandon("shared", default));
        user.UserId = first;
        Assert.Equal("private reply", await Reserve("shared"));
    }

    [PlanningFact]
    public async Task AKeyCountsForADayAndAReplyTooLargeIsNotKept()
    {
        await Reserve("day");
        await Keys.Complete("day", "the reply", default);
        clock.Advance(McpIdempotencyRules.Retention - TimeSpan.FromMinutes(1));
        Assert.Equal("the reply", await Reserve("day"));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(await Reserve("day"));

        await Reserve("large");
        await Keys.Complete("large", new string('x', McpIdempotencyRules.MaxResultLength + 1), default);
        await Refused("idempotency_key_pending", "large");
    }

    [PlanningFact]
    public async Task ANewKeyTakesThePlaceOfTheOldestWhenAUserHasTooMany()
    {
        await using var db = PlanningDatabase.SecurityContext(database.Source!);
        db.McpIdempotency.AddRange(
            Enumerable
                .Range(0, McpIdempotencyRules.MaxEntries)
                .Select(index => new McpIdempotencyEntry
                {
                    UserId = user.UserId,
                    Key = $"key-{index}",
                    Action = Action,
                    Hash = Hash,
                    Result = "the reply",
                    CreatedUtc = clock.GetUtcNow().AddSeconds(index - McpIdempotencyRules.MaxEntries),
                })
        );
        await db.SaveChangesAsync();
        Assert.Null(await Reserve("newest"));
        var own = db.McpIdempotency.AsNoTracking().Where(row => row.UserId == user.UserId);
        Assert.Equal(McpIdempotencyRules.MaxEntries, await own.CountAsync());
        Assert.False(await own.AnyAsync(row => row.Key == "key-0"));
        Assert.True(await own.AnyAsync(row => row.Key == "key-1"));
    }

    public void Dispose() => services?.Dispose();
}
