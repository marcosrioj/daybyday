using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

public sealed class SecurityAttemptGuardTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset CurrentUtc { get; set; } = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => CurrentUtc;
    }

    private sealed class AuditLog : ISecurityAuditStore
    {
        public List<(string Scope, string Outcome, Guid Correlation)> Events { get; } = [];

        public Task Audit(string scope, string outcome, Guid correlation, CancellationToken ct)
        {
            Events.Add((scope, outcome, correlation));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task FailedCredentialsThrottleOtherRequestsAndSuccessfulAttemptsResetTheDelay()
    {
        var clock = new Clock();
        var log = new AuditLog();
        await using var provider = new ServiceCollection()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<ISecurityAuditStore>(log)
            .AddSecurityPersistence()
            .BuildServiceProvider(validateScopes: true);
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();
        var session = first.ServiceProvider.GetRequiredService<ISecurityAttemptGuard>();
        var mcp = second.ServiceProvider.GetRequiredService<ISecurityAttemptGuard>();

        static Task<bool> Denied() => Task.FromException<bool>(ApiErrorException.Denied);
        static Task<bool> Allowed() => Task.FromResult(true);

        var wrong = await Assert.ThrowsAsync<ApiErrorException>(() =>
            session.Attempt("unlock", Denied, default)
        );
        Assert.Equal(401, wrong.Status);
        var blocked = await Assert.ThrowsAsync<ApiErrorException>(() =>
            mcp.Attempt("mcp_grants", Allowed, default)
        );
        Assert.Equal(429, blocked.Status);
        var id = log.Events[0].Correlation;
        Assert.Collection(
            log.Events,
            entry => Assert.Equal(("unlock", "started", id), entry),
            entry => Assert.Equal(("unlock", "failed", id), entry)
        );

        clock.CurrentUtc = clock.CurrentUtc.AddSeconds(1);
        await Assert.ThrowsAsync<ApiErrorException>(() => session.Attempt("unlock", Denied, default));
        clock.CurrentUtc = clock.CurrentUtc.AddSeconds(1);
        var stillBlocked = await Assert.ThrowsAsync<ApiErrorException>(() =>
            mcp.Attempt("mcp_grants", Allowed, default)
        );
        Assert.Equal(429, stillBlocked.Status);
        clock.CurrentUtc = clock.CurrentUtc.AddSeconds(1);
        Assert.True(await mcp.Attempt("mcp_grants", Allowed, default));
        Assert.Equal(("mcp_grants", "ok", log.Events[^2].Correlation), log.Events[^1]);

        await Assert.ThrowsAsync<ApiErrorException>(() => session.Attempt("unlock", Denied, default));
        clock.CurrentUtc = clock.CurrentUtc.AddSeconds(1);
        Assert.True(await session.Attempt("unlock", Allowed, default));
    }
}
