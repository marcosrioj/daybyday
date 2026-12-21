using System.Security.Cryptography;
using DayByDay.Api.Host.Configuration;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;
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
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly GoogleConnectionTests.Provider provider = new();

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow;
    }

    private sealed class Rig : IDisposable
    {
        public required ServiceProvider Services { get; init; }
        public required GoogleConnection Connection { get; init; }
        public required GoogleGrantStore Grants { get; init; }
        public required IGoogleGrantVault Vault { get; init; }
        public required IUserDirectory Directory { get; init; }

        public void Dispose()
        {
            Connection.Dispose();
            Services.Dispose();
        }
    }

    private async Task<Rig> Owner()
    {
        File.WriteAllText(Path.Combine(folder, "owner-email"), GoogleConnectionTests.Email);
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
            .AddSingleton<IGoogleGrantVault>(provider => new GoogleGrantVault(
                new Lazy<IDbContextFactory<DayByDay.Security.Common.Persistence.DbContext.SecurityDbContext>>(
                    provider.GetRequiredService<
                        IDbContextFactory<DayByDay.Security.Common.Persistence.DbContext.SecurityDbContext>
                    >
                ),
                clock,
                folder
            ))
            .BuildServiceProvider();
        var grants = new GoogleGrantStore(new Machine(folder), folder);
        var rig = new Rig
        {
            Services = services,
            Grants = grants,
            Vault = services.GetRequiredService<IGoogleGrantVault>(),
            Directory = services.GetRequiredService<IUserDirectory>(),
            Connection = new GoogleConnection(
                grants,
                clock,
                new HttpClient(provider),
                services.GetRequiredService<IUserDirectory>(),
                services.GetRequiredService<IGoogleGrantVault>()
            ),
        };
        // The owner sets the installation up, which creates the Google client the members share.
        var url = rig.Connection.Begin(
            new GoogleClientRequestDto
            {
                ClientId = GoogleConnectionTests.Client,
                ClientSecret = "fixture-secret",
            },
            "b",
            Local,
            GooglePurpose.Setup,
            null
        );
        var state = provider.Record(url, Local);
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
        // The owner's files were not touched, and the database holds no readable token.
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
        var key = Path.Combine(folder, "user-grants.key");
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(key));
        }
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

        // Their own Google client, the occurrences consent and setup are the owner's.
        var client = Assert.Throws<ApiErrorException>(() =>
            rig.Connection.Begin(
                new GoogleClientRequestDto { ClientId = GoogleConnectionTests.Client, ClientSecret = "x" },
                "m",
                Local,
                GooglePurpose.Integration,
                null,
                member
            )
        );
        Assert.Equal("owner_only", client.Message);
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

        using var credentials = new MemberCalendarCredentials(
            rig.Vault,
            rig.Grants,
            new Clock(),
            new HttpClient(provider)
        );
        Assert.Equal("fixture-access", await credentials.GetAccessToken(member, default));
        Assert.Equal("fixture-access", await credentials.GetAccessToken(member, default));
        Assert.Equal(1, provider.Refreshes);
        // A member with no grant has no access, and never borrows the owner's.
        Assert.Null(await credentials.GetAccessToken(Guid.NewGuid(), default));
        Assert.Equal(1, provider.Refreshes);

        // Disconnecting removes only that member's grant.
        Assert.True(await rig.Vault.Remove(member, default));
        Assert.Null(await credentials.GetAccessToken(member, default));
    }

    private sealed class OwnerCalendar : IGoogleCalendarCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) =>
            ValueTask.FromResult<string?>("owner-access");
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

        using var tokens = new MemberCalendarCredentials(
            rig.Vault,
            rig.Grants,
            new Clock(),
            new HttpClient(provider)
        );
        var ownerMail = new GoogleMailCredentials(rig.Grants, new OwnerCalendar());
        UserMailCredentials For(Guid id) => new(new TestUser(id), ownerMail, rig.Vault, tokens);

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

        // The owner keeps the installation's grant, with the owner's token.
        var owner = For(OwnerUser.OwnerId);
        Assert.NotEqual(email, owner.Account());
        if (await owner.GetAccess(default) is { } ownerAccess)
        {
            Assert.Equal("owner-access", ownerAccess.Token);
        }

        // Disconnecting Google takes the mailbox away with it.
        Assert.True(await rig.Vault.Remove(member, default));
        Assert.Null(mine.Account());
        Assert.Null(await mine.GetAccess(default));
    }

    [PlanningFact]
    public async Task MailStateAndNotificationsAreKeptApartForEachUser()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var owner = new MailStore(MailFolders.For(folder, OwnerUser.OwnerId));
        var one = new MailStore(MailFolders.For(folder, first));
        var two = new MailStore(MailFolders.For(folder, second));
        Assert.Equal(folder, MailFolders.For(folder, OwnerUser.OwnerId));
        Assert.NotEqual(MailFolders.For(folder, first), MailFolders.For(folder, second));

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
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(MailFolders.For(folder, first)!)
            );
        }

        // Removing a member removes their mail state and nothing of anyone else's.
        await new MailEraser(folder).Erase(first, default);
        Assert.False(Directory.Exists(Path.Combine(folder, "users", first.ToString("N"))));
        Assert.Empty(new MailStore(MailFolders.For(folder, first)).Notifications());
        Assert.False(new MailStore(MailFolders.For(folder, first)).Read().TriageEnabled);
        two.Update(state => state with { TriageEnabled = true });
        await new MailEraser(folder).Erase(first, default);
        Assert.True(two.Read().TriageEnabled);

        // With nowhere safe to keep a member's files the store is unavailable, and never the owner's.
        var nowhere = new MailStore(MailFolders.For(Path.Combine(folder, "missing"), first));
        Assert.ThrowsAny<Exception>(() => nowhere.Update(state => state with { TriageEnabled = true }));
        Assert.False(owner.Read().TriageEnabled);
    }

    public void Dispose()
    {
        provider.Dispose();
        Directory.Delete(folder, true);
    }
}
