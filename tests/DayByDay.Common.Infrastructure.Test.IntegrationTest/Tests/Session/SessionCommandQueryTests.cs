using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Notifications;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Business.Session.Notifications;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

public sealed class SessionCommandQueryTests
{
    private sealed class UnlockListener(bool fail) : INotificationHandler<VaultUnlockedNotification>
    {
        public int Calls { get; private set; }

        public Task Handle(VaultUnlockedNotification notification, CancellationToken ct)
        {
            Calls++;
            return fail
                ? Task.FromException(new InvalidOperationException("synthetic failure"))
                : Task.CompletedTask;
        }
    }

    private static ServiceProvider CreateProvider(UnlockListener listener) =>
        new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<Vault>()
            .AddSingleton<INotificationHandler<VaultUnlockedNotification>>(listener)
            .AddSessionBusiness()
            .BuildServiceProvider(validateScopes: true);

    [Fact]
    public async Task SuccessfulNotificationKeepsTheIssuedSessionUntilExplicitLock()
    {
        var listener = new UnlockListener(fail: false);
        await using var provider = CreateProvider(listener);
        await using var scope = provider.CreateAsyncScope();
        var vault = scope.ServiceProvider.GetRequiredService<Vault>();
        var token = vault.Start(RandomNumberGenerator.GetBytes(32), 5);
        var generation = vault.Authorize(token);
        var notifier = scope.ServiceProvider.GetRequiredService<VaultUnlockNotifier>();

        await notifier.Notify(default);

        Assert.Equal(1, listener.Calls);
        Assert.False(generation.IsCancellationRequested);
        var service = scope.ServiceProvider.GetRequiredService<ISessionService>();
        Assert.True(await service.Activity(token, default));
        Assert.True(await service.Lock(default));
        Assert.True(generation.IsCancellationRequested);
        await Assert.ThrowsAsync<ApiErrorException>(() => service.Activity(token, default));
    }

    [Fact]
    public async Task FailedNotificationLocksTheVaultAndPropagatesFailure()
    {
        var listener = new UnlockListener(fail: true);
        await using var provider = CreateProvider(listener);
        await using var scope = provider.CreateAsyncScope();
        var vault = scope.ServiceProvider.GetRequiredService<Vault>();
        var token = vault.Start(RandomNumberGenerator.GetBytes(32), 5);
        var generation = vault.Authorize(token);
        var notifier = scope.ServiceProvider.GetRequiredService<VaultUnlockNotifier>();

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => notifier.Notify(default));

        Assert.Equal("synthetic failure", failure.Message);
        Assert.Equal(1, listener.Calls);
        Assert.True(generation.IsCancellationRequested);
        Assert.False(vault.Active);
        Assert.Throws<ApiErrorException>(() => vault.Authorize(token));
    }
}
