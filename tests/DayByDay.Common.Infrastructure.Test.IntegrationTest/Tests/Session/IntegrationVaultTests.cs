using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Security.Business.Session.Integrations;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

// The connected accounts of every user in a disposable database. All people and accounts are synthetic.
[Collection("planning")]
public sealed class IntegrationVaultTests(PlanningDatabase database)
{
    private static string Key() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static readonly string Shared = Key();

    private IntegrationVault Vault(string? key = null)
    {
        var services = new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton(TimeProvider.System)
            .AddSecurityPersistence()
            .BuildServiceProvider();
        return new(
            services.GetRequiredService<IDbContextFactory<SecurityDbContext>>(),
            TimeProvider.System,
            GrantCipher.For(key ?? Shared)
        );
    }

    private static IntegrationGrant Grant(string? subject = null, string provider = "google") =>
        new(
            provider,
            subject ?? "sub-" + Guid.NewGuid().ToString("N"),
            $"account-{Guid.NewGuid():N}@example.test",
            "client",
            "fixture-refresh",
            [Capabilities.Tasks, Capabilities.Calendar, Capabilities.Mail]
        );

    private async Task<Guid> Person()
    {
        var id = Guid.NewGuid();
        await using var db = PlanningDatabase.SecurityContext(database.Source!);
        db.Users.Add(
            new User
            {
                Id = id,
                Email = $"person-{id:N}@example.test",
                Role = UserRoles.User,
                CreatedUtc = DateTimeOffset.UtcNow,
                LastSeenUtc = DateTimeOffset.UtcNow,
            }
        );
        await db.SaveChangesAsync();
        return id;
    }

    [PlanningFact]
    public async Task AnAccountIsStoredSealedForItsUserAndProvider()
    {
        var vault = Vault();
        var user = await Person();
        var grant = Grant();
        await vault.Save(user, grant, default);

        foreach (var read in new[] { await vault.Get(user, "google", default), vault.Peek(user, "google") })
        {
            Assert.Equal(
                (grant.Subject, grant.Email, "fixture-refresh"),
                (read!.Subject, read.Email, read.RefreshToken)
            );
            Assert.Equal(grant.Capabilities, read.Capabilities);
        }
        Assert.Null(await vault.Get(user, "other", default));

        await using var db = PlanningDatabase.SecurityContext(database.Source!);
        var stored = await db.Integrations.AsNoTracking().SingleAsync(row => row.UserId == user);
        Assert.DoesNotContain("fixture-refresh", Encoding.UTF8.GetString(stored.Payload));

        // A payload copied to another user or provider does not open.
        var thief = await Person();
        foreach (var (owner, provider) in new[] { (thief, "google"), (user, "other") })
        {
            db.Integrations.Add(
                new IntegrationEntry
                {
                    UserId = owner,
                    Provider = provider,
                    Subject = "copy-" + owner.ToString("N"),
                    Email = "copy@example.test",
                    Payload = stored.Payload,
                    CreatedUtc = DateTimeOffset.UtcNow,
                    UpdatedUtc = DateTimeOffset.UtcNow,
                }
            );
            await db.SaveChangesAsync();
            var copied = await Assert.ThrowsAsync<ApiErrorException>(() =>
                vault.Get(owner, provider, default)
            );
            Assert.Equal("provider_reconnect", copied.Message);
        }

        // Another key cannot open it, and a host without a key opens nothing.
        foreach (var (key, code) in new[] { (Key(), "provider_reconnect"), (" ", "provider_unavailable") })
        {
            var denied = await Assert.ThrowsAsync<ApiErrorException>(() =>
                Vault(key).Get(user, "google", default)
            );
            Assert.Equal((code, 503), (denied.Message, denied.Status));
        }
    }

    [PlanningFact]
    public async Task OneAccountBelongsToOneUserUntilItIsRemoved()
    {
        var vault = Vault();
        var first = await Person();
        var second = await Person();
        var grant = Grant();
        await vault.Save(first, grant, default);
        // Connecting it again renews it.
        await vault.Save(first, grant with { RefreshToken = "renewed" }, default);
        Assert.Equal("renewed", vault.Peek(first, "google")!.RefreshToken);

        var taken = await Assert.ThrowsAsync<ApiErrorException>(() => vault.Save(second, grant, default));
        Assert.Equal(("integration_in_use", 409), (taken.Message, taken.Status));
        Assert.Null(vault.Peek(second, "google"));

        Assert.True(await vault.Remove(first, "google", default));
        Assert.False(await vault.Remove(first, "google", default));
        await vault.Save(second, grant, default);
        Assert.Equal(grant.Subject, vault.Peek(second, "google")!.Subject);
    }

    [PlanningFact]
    public async Task TwoUsersWhoConnectTheSameAccountAtOnceCannotBothHaveIt()
    {
        var vault = Vault();
        var grant = Grant();
        var results = await Task.WhenAll(
            Enumerable
                .Range(0, 6)
                .Select(async _ =>
                {
                    var user = await Person();
                    try
                    {
                        await vault.Save(user, grant, default);
                        return null;
                    }
                    catch (ApiErrorException error)
                    {
                        return error.Message;
                    }
                })
        );
        Assert.Single(results, code => code == null);
        Assert.All(results.OfType<string>(), code => Assert.Equal("integration_in_use", code));
    }

    [PlanningFact]
    public async Task ListsNameTheAccountsAndLeaveOutPeopleWhoAreDisabled()
    {
        var vault = Vault();
        var active = await Person();
        var disabled = await Person();
        var mine = Grant();
        var other = Grant(provider: "other");
        var theirs = Grant();
        await vault.Save(active, mine, default);
        await vault.Save(active, other, default);
        await vault.Save(disabled, theirs, default);
        await using (var db = PlanningDatabase.SecurityContext(database.Source!))
        {
            await db
                .Users.Where(user => user.Id == disabled)
                .ExecuteUpdateAsync(set => set.SetProperty(user => user.DisabledUtc, DateTimeOffset.UtcNow));
        }

        Assert.Equal(
            [("google", mine.Email), ("other", other.Email)],
            (await vault.List(active, default)).Select(item => (item.Provider, item.Email))
        );
        // The worker sees each active user once, however many accounts they connected.
        var users = await vault.Users(default);
        Assert.Single(users, active);
        Assert.DoesNotContain(disabled, users);

        Assert.Equal([active], await vault.FindByEmail("google", mine.Email, default));
        Assert.Empty(await vault.FindByEmail("other", mine.Email, default));
        Assert.Empty(await vault.FindByEmail("google", theirs.Email, default));
    }
}
