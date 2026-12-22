using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Knowledge.Common.Persistence.Extensions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Business.Session.Users.Service;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

// Everything here uses synthetic people on a disposable database. Each test makes its own users, because
// the database is shared across tests.
[Collection("planning")]
public sealed class UserTests(PlanningDatabase database)
{
    private sealed class Sessions : IUserSessions
    {
        public List<Guid> Revoked { get; } = [];

        public void RevokeUser(Guid userId) => Revoked.Add(userId);
    }

    private sealed class Spy : IUserDataEraser
    {
        public string Module => "spy";

        public List<Guid> Erased { get; } = [];

        public Task Erase(Guid userId, CancellationToken ct)
        {
            Erased.Add(userId);
            return Task.CompletedTask;
        }
    }

    private sealed class Server : IDisposable
    {
        private readonly ServiceProvider services;

        // The database is shared by every test, so sign-up is unlimited unless a test asks for a limit.
        public Server(NpgsqlDataSource source, bool signup, int maxMembers = 0, int perHour = 0)
        {
            Sessions = new Sessions();
            Spy = new Spy();
            Clock = new TestClock(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
            User = new TestUser(OwnerUser.OwnerId);
            services = new ServiceCollection()
                .AddSingleton(source)
                .AddSingleton<TimeProvider>(Clock)
                .AddSingleton<ICurrentUser>(User)
                .AddSingleton(
                    new UserOptions
                    {
                        SignupOpen = signup,
                        MaxMembers = maxMembers,
                        SignupsPerHour = perHour,
                    }
                )
                .AddSingleton<IUserSessions>(Sessions)
                .AddSingleton<IUserDataEraser>(Spy)
                .AddSingleton<IUserDataEraser, UserEraser>()
                .AddSingleton<IUserDataEraser, KnowledgeEraser>()
                .AddSecurityPersistence()
                .AddKnowledgePersistence(OwnerUser.OwnerId)
                .AddMediatR(config => config.RegisterServicesFromAssemblyContaining<UserService>())
                .AddSingleton<IUserDirectory, UserDirectory>()
                .AddScoped<IUserService, UserService>()
                .BuildServiceProvider();
        }

        public TestClock Clock { get; }
        public TestUser User { get; }
        public Sessions Sessions { get; }
        public Spy Spy { get; }
        public IUserDirectory Directory => services.GetRequiredService<IUserDirectory>();
        public IUserService Users =>
            services.CreateScope().ServiceProvider.GetRequiredService<IUserService>();

        public void Dispose() => services.Dispose();
    }

    private static string Subject() => "sub-" + Guid.NewGuid().ToString("N");

    private static string Email() => $"person-{Guid.NewGuid():N}@example.test";

    [PlanningFact]
    public async Task TheOwnerKeepsTheFixedIdAndTheFirstSignInPinsTheirGoogleAccount()
    {
        // A database of its own, so the pin never reaches the tests that sign the owner in with their own subject.
        await using var own = await database.Isolated();
        using var server = new Server(own.Source, signup: false);
        var email = Email();
        Assert.Equal(
            OwnerUser.OwnerId,
            await server.Directory.SignIn(Subject(), email, owner: true, default)
        );
        await using var db = PlanningDatabase.SecurityContext(own.Source);
        var row = await db.Users.SingleAsync(user => user.Id == OwnerUser.OwnerId);
        var pinned = row.GoogleSubject;
        Assert.Equal(UserRoles.Owner, row.Role);
        // The same Google account signs in again as the owner.
        Assert.Equal(OwnerUser.OwnerId, await server.Directory.SignIn(pinned, email, owner: true, default));
        // Another Google account behind the owner's address never becomes the owner and changes nothing.
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Directory.SignIn(Subject(), email, owner: true, default)
        );
        Assert.Equal("google_consent_invalid", error.Message);
        await using var after = PlanningDatabase.SecurityContext(own.Source);
        Assert.Equal(
            pinned,
            (await after.Users.SingleAsync(user => user.Id == OwnerUser.OwnerId)).GoogleSubject
        );
    }

    [PlanningFact]
    public async Task ClosedSignupDeniesUnknownPeopleAndOpenSignupCreatesMembers()
    {
        var subject = Subject();
        var email = Email();
        using (var closed = new Server(database.Source!, signup: false))
        {
            await Assert.ThrowsAsync<ApiErrorException>(() =>
                closed.Directory.SignIn(subject, email, owner: false, default)
            );
        }
        using var open = new Server(database.Source!, signup: true);
        var id = await open.Directory.SignIn(subject, email, owner: false, default);
        Assert.NotEqual(OwnerUser.OwnerId, id);
        Assert.Equal(id, await open.Directory.SignIn(subject, email, owner: false, default));
        // A second Google account never takes over an email another user already holds.
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            open.Directory.SignIn(Subject(), email, owner: false, default)
        );
        // Known members still sign in after sign-up closes.
        using var closedAgain = new Server(database.Source!, signup: false);
        Assert.Equal(id, await closedAgain.Directory.SignIn(subject, email, owner: false, default));
    }

    [PlanningFact]
    public async Task SignupStopsAtTheMemberCapAndRemovingAMemberFreesAPlace()
    {
        // A database of its own, so the cap counts only the people this test makes.
        await using var own = await database.Isolated();
        await using var db = PlanningDatabase.SecurityContext(own.Source);
        using var server = new Server(own.Source, signup: true, maxMembers: 1);
        var subject = Subject();
        var email = Email();
        var first = await server.Directory.SignIn(subject, email, owner: false, default);
        var full = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Directory.SignIn(Subject(), Email(), owner: false, default)
        );
        Assert.Equal(("signup_full", 403), (full.Message, full.Status));
        // Nothing was recorded for the refused person, and the member who is already in is not affected.
        Assert.Equal(1, await db.Users.CountAsync(user => user.Role == UserRoles.Member));
        Assert.Equal(first, await server.Directory.SignIn(subject, email, owner: false, default));

        Assert.True(await server.Users.Remove(first, default));
        Assert.NotEqual(first, await server.Directory.SignIn(Subject(), Email(), owner: false, default));
    }

    [PlanningFact]
    public async Task SignupsInOneHourAreLimitedAndTheWindowSlidesOn()
    {
        // A database of its own, so the hour holds only the people this test makes.
        await using var own = await database.Isolated();
        using var limited = new Server(own.Source, signup: true, perHour: 1);
        await limited.Directory.SignIn(Subject(), Email(), owner: false, default);
        var busy = await Assert.ThrowsAsync<ApiErrorException>(() =>
            limited.Directory.SignIn(Subject(), Email(), owner: false, default)
        );
        Assert.Equal(("signup_limited", 429), (busy.Message, busy.Status));
        limited.Clock.Advance(TimeSpan.FromMinutes(61));
        await limited.Directory.SignIn(Subject(), Email(), owner: false, default);
    }

    [PlanningFact]
    public async Task AMemberRemovesTheirOwnAccountAfterTypingTheirEmail()
    {
        using var server = new Server(database.Source!, signup: true);
        var email = Email();
        var id = await server.Directory.SignIn(Subject(), email, owner: false, default);
        var other = await server.Directory.SignIn(Subject(), Email(), owner: false, default);

        // Only the member's own email confirms, and the owner's account is the installation.
        server.User.UserId = id;
        var wrong = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Users.RemoveAccount(new("someone@example.test"), default)
        );
        Assert.Equal(("invalid_confirmation", 422), (wrong.Message, wrong.Status));
        Assert.Empty(server.Spy.Erased);
        Assert.True(await server.Users.RemoveAccount(new(" " + email.ToUpperInvariant() + " "), default));
        Assert.Contains(id, server.Sessions.Revoked);
        Assert.Contains(id, server.Spy.Erased);
        await using var db = PlanningDatabase.SecurityContext(database.Source!);
        Assert.False(await db.Users.AnyAsync(user => user.Id == id));
        Assert.True(await db.Users.AnyAsync(user => user.Id == other));
        Assert.DoesNotContain(other, server.Spy.Erased);

        server.User.UserId = OwnerUser.OwnerId;
        var owner = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Users.RemoveAccount(new("owner@example.test"), default)
        );
        Assert.Equal(("owner_cannot_be_changed", 409), (owner.Message, owner.Status));
    }

    [PlanningFact]
    public async Task DisablingAMemberBlocksSignInAndEndsTheirSessions()
    {
        using var server = new Server(database.Source!, signup: true);
        var subject = Subject();
        var email = Email();
        var id = await server.Directory.SignIn(subject, email, owner: false, default);

        Assert.True(await server.Users.Disable(id, true, default));
        Assert.Contains(id, server.Sessions.Revoked);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Directory.SignIn(subject, email, false, default)
        );

        Assert.True(await server.Users.Disable(id, false, default));
        Assert.Equal(id, await server.Directory.SignIn(subject, email, false, default));
    }

    [PlanningFact]
    public async Task TheOwnerCannotBeDisabledOrRemoved()
    {
        using var server = new Server(database.Source!, signup: false);
        var disable = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Users.Disable(OwnerUser.OwnerId, true, default)
        );
        Assert.Equal("owner_cannot_be_changed", disable.Message);
        var remove = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Users.Remove(OwnerUser.OwnerId, default)
        );
        Assert.Equal("owner_cannot_be_changed", remove.Message);
    }

    [PlanningFact]
    public async Task KnowledgeStaysWithItsUserAndSharedTagNamesDoNotClash()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await using (var db = Scoped(first))
        {
            var tag = new Tag
            {
                Id = Guid.NewGuid(),
                UserId = first,
                Name = "shared",
            };
            db.Tags.Add(tag);
            db.Questions.Add(Question(first, "Private question?"));
            await db.SaveChangesAsync();
        }
        await using (var db = Scoped(second))
        {
            // The same tag name is fine for another user, and the first user's rows are invisible.
            db.Tags.Add(
                new Tag
                {
                    Id = Guid.NewGuid(),
                    UserId = second,
                    Name = "shared",
                }
            );
            await db.SaveChangesAsync();
            Assert.Empty(await db.Questions.ToListAsync());
            Assert.Single(await db.Tags.ToListAsync());
        }
        await using (var db = Scoped(first))
        {
            Assert.Single(await db.Questions.ToListAsync());
        }
        // A context nobody scoped matches nothing.
        await using var unscoped = PlanningDatabase.KnowledgeContext(database.Source!);
        Assert.Empty(
            await unscoped.Questions.Where(row => row.Question == "Private question?").ToListAsync()
        );
    }

    [PlanningFact]
    public async Task RemovingAMemberErasesTheirDataAndLeavesEveryoneElsesAlone()
    {
        using var server = new Server(database.Source!, signup: true);
        var keep = await server.Directory.SignIn(Subject(), Email(), owner: false, default);
        var drop = await server.Directory.SignIn(Subject(), Email(), owner: false, default);
        foreach (var user in new[] { keep, drop })
        {
            await using var db = Scoped(user);
            db.Questions.Add(Question(user, "Whose question?"));
            await db.SaveChangesAsync();
            await using var security = PlanningDatabase.SecurityContext(database.Source!);
            security.UserScope = user;
            security.Activity.Add(
                new ActivityEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = user,
                    Source = "web",
                    Action = "test",
                    Status = "done",
                    Target = "",
                    Detail = "",
                    Outcome = "",
                    StartedUtc = DateTimeOffset.UtcNow,
                }
            );
            await security.SaveChangesAsync();
        }

        Assert.True(await server.Users.Remove(drop, default));

        Assert.Equal([drop], server.Spy.Erased);
        Assert.Contains(drop, server.Sessions.Revoked);
        await using (var db = Scoped(drop))
        {
            Assert.Empty(await db.Questions.ToListAsync());
        }
        await using (var db = Scoped(keep))
        {
            Assert.Single(await db.Questions.ToListAsync());
        }
        await using var check = PlanningDatabase.SecurityContext(database.Source!);
        Assert.False(await check.Users.AnyAsync(user => user.Id == drop));
        Assert.True(await check.Users.AnyAsync(user => user.Id == keep));
        check.UserScope = drop;
        Assert.Empty(await check.Activity.ToListAsync());
        check.UserScope = keep;
        Assert.Single(await check.Activity.ToListAsync());
    }

    [Theory]
    [InlineData("/api/questions", "GET", true)]
    [InlineData("/api/questions/abc", "DELETE", true)]
    [InlineData("/api/planning/google-tasks", "POST", true)]
    [InlineData("/api/activity", "GET", true)]
    [InlineData("/api/oauth/connections", "GET", true)]
    [InlineData("/api/session", "GET", true)]
    [InlineData("/api/session/logout", "POST", true)]
    [InlineData("/api/session/google", "POST", true)]
    [InlineData("/api/session/google", "DELETE", true)]
    [InlineData("/api/planning/sync/run", "POST", true)]
    [InlineData("/api/mail", "GET", true)]
    [InlineData("/api/mail/notifications", "GET", true)]
    [InlineData("/api/mail/notifications/read", "PUT", true)]
    [InlineData("/api/mail/messages", "POST", true)]
    [InlineData("/api/mail/settings", "PUT", true)]
    [InlineData("/api/mail/watch", "POST", true)]
    [InlineData("/api/mail/watch", "DELETE", true)]
    [InlineData("/api/mail/other", "GET", false)]
    [InlineData("/api/account/removal", "POST", true)]
    [InlineData("/api/account/removal", "GET", false)]
    [InlineData("/api/account", "DELETE", false)]
    [InlineData("/api/openai", "GET", true)]
    [InlineData("/api/openai", "PUT", false)]
    [InlineData("/api/openai/settings", "PUT", false)]
    [InlineData("/api/openai/platform/key", "PUT", false)]
    [InlineData("/api/openai/chatgpt/connect", "POST", false)]
    [InlineData("/api/openai/chatgpt", "DELETE", false)]
    [InlineData("/api/backups", "GET", true)]
    [InlineData("/api/backups", "POST", true)]
    [InlineData("/api/backups/upload", "POST", true)]
    [InlineData("/api/backups/00000000-0000-0000-0000-000000000001/restore", "POST", true)]
    [InlineData("/api/mcp-access", "GET", true)]
    [InlineData("/api/mcp-access", "POST", false)]
    [InlineData("/api/mcp-access", "DELETE", false)]
    [InlineData("/api/users", "GET", false)]
    [InlineData("/api/anything-new", "GET", false)]
    public void MembersReachOnlyTheirOwnAreasAndNewRoutesStartOwnerOnly(
        string path,
        string method,
        bool allowed
    ) => Assert.Equal(allowed, DayByDay.Api.Host.Middleware.LocalAccessMiddleware.MemberAllows(path, method));

    private KnowledgeDbContext Scoped(Guid user)
    {
        var db = PlanningDatabase.KnowledgeContext(database.Source!);
        db.UserScope = user;
        return db;
    }

    private static QuestionEntry Question(Guid user, string text) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = user,
            Question = text,
            Version = 1,
            CreatedUtc = DateTimeOffset.UtcNow,
            UpdatedUtc = DateTimeOffset.UtcNow,
            Source = "web",
        };
}
