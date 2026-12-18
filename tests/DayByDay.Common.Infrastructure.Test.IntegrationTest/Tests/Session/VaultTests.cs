using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

public sealed class VaultTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void OnlyHumanActivityRenewsIdleAndAbsoluteDeadlineWins()
    {
        Clock clock = new();
        using var vault = new Vault(clock);
        var token = vault.Start(RandomNumberGenerator.GetBytes(32), 5);
        var lifetime = vault.Authorize(token);
        clock.Now = clock.Now.AddMinutes(4);
        vault.Authorize(token);
        vault.Authorize(null, true);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.False(vault.Active);
        Assert.True(lifetime.IsCancellationRequested);
        var other = vault.Start(RandomNumberGenerator.GetBytes(32), 5);
        Assert.Throws<ApiErrorException>(() => vault.Authorize(token));
        for (int i = 1; i <= 119; i++)
        {
            clock.Now = clock.Now.AddMinutes(4);
            vault.Authorize(other, activity: true);
        }
        clock.Now = clock.Now.AddMinutes(4);
        Assert.False(vault.Active);
    }

    [Fact]
    public void CipherBindsPurposeRecordAndRevision()
    {
        using var vault = new Vault(TimeProvider.System);
        var key = RandomNumberGenerator.GetBytes(32);
        vault.Start(key, 5);
        var bytes = vault.Encrypt("item/X/1", "private");
        Assert.NotEqual(bytes, vault.Encrypt("item/X/1", "private"));
        foreach (var purpose in new[] { "item/Y/1", "item/X/2", "history/X/1" })
        {
            Assert.ThrowsAny<CryptographicException>(() => vault.Decrypt<string>(purpose, bytes));
        }

        bytes[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => vault.Decrypt<string>("item/X/1", bytes));
        vault.Lock();
        Assert.Throws<ApiErrorException>(() => vault.Encrypt("item/X/1", "private"));
    }
}
