using System.Security.Cryptography;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

// A member connects their own Google account to the owner's Google client. Everything here is synthetic and the
// provider is a fixture, so no request leaves the machine.
[Collection("planning")]
public sealed class MemberGoogleTests(PlanningDatabase database) : IDisposable
{
    private const string Local = "https://localhost:7443";
    private readonly string vaultKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private readonly GoogleConnectionTests.Provider provider = new();

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow;
    }

    private sealed class Rig : IDisposable
    {
        public required ServiceProvider Services { get; init; }
        public required GoogleConnection Connection { get; init; }
        public required GoogleClients Clients { get; init; }
        public required IGoogleGrantVault Vault { get; init; }
        public required IUserDirectory Directory { get; init; }

        public void Dispose()
        {
            Connection.Dispose();
            Services.Dispose();
        }
    }

    private GoogleGrantVault VaultFor(ServiceProvider services, string? key) =>
        new(
            new Lazy<IDbContextFactory<DayByDay.Security.Common.Persistence.DbContext.SecurityDbContext>>(
                services.GetRequiredService<
                    IDbContextFactory<DayByDay.Security.Common.Persistence.DbContext.SecurityDbContext>
                >
            ),
            new Clock(),
            key
        );

    private async Task<Rig> Owner()
    {
        var clock = new Clock();
        var services = new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(
                new UserOptions
                {
                    SignupOpen = true,
                    MaxMembers = 0,
                    SignupsPerHour = 0,
                }
            )
            .AddSecurityPersistence()
            .AddSingleton<IUserDirectory, UserDirectory>()
            .BuildServiceProvider();
        var vault = VaultFor(services, vaultKey);
        var clients = new GoogleClients(
            GoogleConnectionTests.Email,
            GoogleConnectionTests.Client,
            "fixture-secret"
        );
        var rig = new Rig
        {
            Services = services,
            Clients = clients,
            Vault = vault,
            Directory = services.GetRequiredService<IUserDirectory>(),
            Connection = new GoogleConnection(
                clients,
                clock,
                new HttpClient(provider),
                services.GetRequiredService<IUserDirectory>(),
                vault
            ),
        };
        // The owner signs in with the Google client the members share.
        var url = rig.Connection.Begin(new(), "b", Local, GooglePurpose.Login, null);
        var state = provider.Record(url, Local, login: true);
        var done = await rig.Connection.CompleteSignIn("b", Local, state, state, default);
        Assert.Equal(OwnerUser.OwnerId, done.UserId);
        return rig;
    }

    private async Task<Guid> SignInMember(Rig rig, string email, string subject)
    {
        provider.PersonEmail = email;
        provider.PersonSubject = subject;
        var url = rig.Connection.Begin(new(), "m", Local, GooglePurpose.Login, null);
        var state = provider.Record(url, Local, login: true);
        var done = await rig.Connection.CompleteSignIn("m", Local, state, state, default);
        return done.UserId!.Value;
    }

    [PlanningFact]
    public async Task AMemberConnectsOwnGoogleAndItIsStoredEncrypted()
    {
        using var rig = await Owner();
        var email = $"member-{Guid.NewGuid():N}@example.test";
        var member = await SignInMember(rig, email, "sub-" + Guid.NewGuid().ToString("N"));
        Assert.NotEqual(OwnerUser.OwnerId, member);

        provider.Mail = GoogleConnectionTests.ManagedMailScopes;
        var url = rig.Connection.Begin(new(), "m", Local, GooglePurpose.Integration, null, member);
        var state = provider.Record(url, Local);
        await rig.Connection.CompleteSignIn("m", Local, state, state, default);

        var grant = await rig.Vault.Get(member, default);
        Assert.NotNull(grant);
        Assert.Equal("fixture-refresh", grant.RefreshToken);
        Assert.Equal(email, grant.Email);
        // Members consent to Gmail like the owner does, and the consent page lets them skip managing mail.
        Assert.True(grant.AllowsMail);
        // The owner's grant was not touched, and the database holds no readable token.
        Assert.Null(await rig.Vault.Get(OwnerUser.OwnerId, default));
        await using var db = PlanningDatabase.SecurityContext(database.Source!);
        var stored = await db.GoogleGrants.AsNoTracking().SingleAsync(row => row.UserId == member);
        Assert.DoesNotContain("fixture-refresh", System.Text.Encoding.UTF8.GetString(stored.Payload));

        // A payload copied to another user does not decrypt.
        var thief = Guid.NewGuid();
        db.GoogleGrants.Add(
            new()
            {
                UserId = thief,
                Payload = stored.Payload,
                CreatedUtc = DateTimeOffset.UtcNow,
                UpdatedUtc = DateTimeOffset.UtcNow,
            }
        );
        await db.SaveChangesAsync();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => rig.Vault.Get(thief, default));
        Assert.Equal("google_reconnect", error.Message);
        await rig.Vault.Remove(thief, default);

        Assert.Contains(member, await rig.Vault.Users(default));

        // Another vault key cannot open it, and a host with no key opens nothing.
        var wrongKey = VaultFor(rig.Services, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var denied = await Assert.ThrowsAsync<ApiErrorException>(() => wrongKey.Get(member, default));
        Assert.Equal("google_reconnect", denied.Message);
        await Assert.ThrowsAsync<ApiErrorException>(() => VaultFor(rig.Services, " ").Get(member, default));
    }

    [PlanningFact]
    public async Task AMemberCannotConnectSomeoneElsesAccountOrChangeTheClient()
    {
        using var rig = await Owner();
        var member = await SignInMember(
            rig,
            $"member-{Guid.NewGuid():N}@example.test",
            "sub-" + Guid.NewGuid().ToString("N")
        );

        // The schedule consent is the owner's.
        Assert.Throws<ApiErrorException>(() =>
            rig.Connection.Begin(
                new() { TaskOccurrences = true },
                "m",
                Local,
                GooglePurpose.Integration,
                null,
                member
            )
        );

        // Consent given with a different Google account than the one they signed in with is refused.
        var url = rig.Connection.Begin(new(), "m", Local, GooglePurpose.Integration, null, member);
        var state = provider.Record(url, Local);
        provider.PersonSubject = "someone-else";
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            rig.Connection.CompleteSignIn("m", Local, state, state, default)
        );
        Assert.Null(await rig.Vault.Get(member, default));
    }

    [PlanningFact]
    public async Task MemberAccessTokensComeFromTheirOwnGrantAndAreCached()
    {
        using var rig = await Owner();
        var member = await SignInMember(
            rig,
            $"member-{Guid.NewGuid():N}@example.test",
            "sub-" + Guid.NewGuid().ToString("N")
        );
        var url = rig.Connection.Begin(new(), "m", Local, GooglePurpose.Integration, null, member);
        var state = provider.Record(url, Local);
        await rig.Connection.CompleteSignIn("m", Local, state, state, default);

        using var tokens = new GoogleAccessTokens(
            rig.Vault,
            rig.Clients,
            new Clock(),
            new HttpClient(provider)
        );
        Assert.Equal("fixture-access", await tokens.GetAccessToken(member, default));
        Assert.Equal("fixture-access", await tokens.GetAccessToken(member, default));
        Assert.Equal(1, provider.Refreshes);
        // A member with no grant has no access, and never borrows the owner's.
        Assert.Null(await tokens.GetAccessToken(Guid.NewGuid(), default));
        Assert.Equal(1, provider.Refreshes);

        // Disconnecting removes only that member's grant.
        Assert.True(await rig.Vault.Remove(member, default));
        Assert.Null(await tokens.GetAccessToken(member, default));
    }

    [PlanningFact]
    public async Task AMembersGmailUsesTheirOwnGrantAndNeverTheOwners()
    {
        using var rig = await Owner();
        var other = await SignInMember(
            rig,
            $"other-{Guid.NewGuid():N}@example.test",
            "sub-" + Guid.NewGuid().ToString("N")
        );
        var email = $"member-{Guid.NewGuid():N}@example.test";
        var member = await SignInMember(rig, email, "sub-" + Guid.NewGuid().ToString("N"));
        provider.Mail = GoogleConnectionTests.ManagedMailScopes;
        var url = rig.Connection.Begin(new(), "m", Local, GooglePurpose.Integration, null, member);
        var state = provider.Record(url, Local);
        await rig.Connection.CompleteSignIn("m", Local, state, state, default);

        using var tokens = new GoogleAccessTokens(
            rig.Vault,
            rig.Clients,
            new Clock(),
            new HttpClient(provider)
        );
        UserMailCredentials For(Guid id) => new(new TestUser(id), rig.Vault, tokens);

        var mine = For(member);
        Assert.Equal(email, mine.Account());
        Assert.True(mine.CanModify());
        var access = await mine.GetAccess(default);
        Assert.NotNull(access);
        Assert.Equal("fixture-access", access.Token);
        Assert.Equal(email, access.Email);

        // Another member has no grant. They get no mailbox, and certainly not the owner's or the first member's.
        var theirs = For(other);
        Assert.Null(theirs.Account());
        Assert.False(theirs.CanModify());
        Assert.Null(await theirs.GetAccess(default));

        // The owner has not connected Google, so the owner has no mailbox either.
        var owner = For(OwnerUser.OwnerId);
        Assert.Null(owner.Account());
        Assert.Null(await owner.GetAccess(default));

        // Disconnecting Google takes the mailbox away with it.
        Assert.True(await rig.Vault.Remove(member, default));
        Assert.Null(mine.Account());
        Assert.Null(await mine.GetAccess(default));
    }

    [PlanningFact]
    public Task MailStateAndNotificationsAreKeptApartForEachUser()
    {
        var documents = new MemoryDocuments();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var owner = new MailStore(documents, OwnerUser.OwnerId);
        var one = new MailStore(documents, first);
        var two = new MailStore(documents, second);

        one.Update(state => state with { TriageEnabled = true, Zone = "America/Toronto" });
        one.Notify(
            new MailNotificationDto(
                Guid.NewGuid(),
                "task",
                "Reply to the quote",
                "task-1",
                "list",
                DateTimeOffset.UtcNow,
                false
            )
        );
        Assert.True(one.Read().TriageEnabled);
        Assert.Single(one.Notifications());
        Assert.False(two.Read().TriageEnabled);
        Assert.Empty(two.Notifications());
        Assert.False(owner.Read().TriageEnabled);
        Assert.Empty(owner.Notifications());

        // Removing a member removes their mail state and nothing of anyone else's.
        two.Update(state => state with { TriageEnabled = true });
        documents.DeleteAll(first);
        Assert.Empty(one.Notifications());
        Assert.False(one.Read().TriageEnabled);
        Assert.True(two.Read().TriageEnabled);
        Assert.False(owner.Read().TriageEnabled);
        return Task.CompletedTask;
    }

    public void Dispose() => provider.Dispose();
}
