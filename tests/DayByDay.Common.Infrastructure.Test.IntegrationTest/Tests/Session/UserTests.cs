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

        public Server(NpgsqlDataSource source, bool signup)
        {
            Sessions = new Sessions();
            Spy = new Spy();
            services = new ServiceCollection()
                .AddSingleton(source)
                .AddSingleton<TimeProvider>(
                    new TestClock(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero))
                )
                .AddSingleton<ICurrentUser>(new TestUser(OwnerUser.OwnerId))
                .AddSingleton(new UserOptions { SignupOpen = signup })
                .AddSingleton<IUserSessions>(Sessions)
                .AddSingleton<IUserDataEraser>(Spy)
                .AddSingleton<IUserDataEraser, UserEraser>()
                .AddSingleton<IUserDataEraser, KnowledgeEraser>()
                .AddSecurityPersistence()
                .AddKnowledgePersistence()
                .AddMediatR(config => config.RegisterServicesFromAssemblyContaining<UserService>())
                .AddSingleton<IUserDirectory, UserDirectory>()
                .AddScoped<IUserService, UserService>()
                .BuildServiceProvider();
        }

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
    public async Task TheOwnerKeepsTheFixedIdAndFollowsTheirGoogleAccount()
    {
        using var server = new Server(database.Source!, signup: false);
        var email = Email();
        Assert.Equal(
            OwnerUser.OwnerId,
            await server.Directory.SignIn(Subject(), email, owner: true, default)
        );
        var again = Subject();
        Assert.Equal(OwnerUser.OwnerId, await server.Directory.SignIn(again, email, owner: true, default));
        await using var db = PlanningDatabase.SecurityContext(database.Source!);
        var row = await db.Users.SingleAsync(user => user.Id == OwnerUser.OwnerId);
        Assert.Equal(again, row.GoogleSubject);
        Assert.Equal(UserRoles.Owner, row.Role);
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
    [InlineData("/api/session/setup", "POST", false)]
    [InlineData("/api/planning/sync/run", "POST", true)]
    [InlineData("/api/mail", "GET", true)]
    [InlineData("/api/mail/notifications", "GET", true)]
    [InlineData("/api/mail/notifications/read", "PUT", true)]
    [InlineData("/api/mail/messages", "POST", true)]
    [InlineData("/api/mail/settings", "PUT", true)]
    [InlineData("/api/mail/watch", "POST", true)]
    [InlineData("/api/mail/watch", "DELETE", true)]
    [InlineData("/api/mail/other", "GET", false)]
    [InlineData("/api/openai", "GET", true)]
    [InlineData("/api/openai/models", "GET", true)]
    [InlineData("/api/openai/settings", "PUT", true)]
    [InlineData("/api/openai/platform/key", "PUT", true)]
    [InlineData("/api/openai/platform/key", "DELETE", true)]
    [InlineData("/api/openai/chatgpt/connect", "POST", false)]
    [InlineData("/api/openai/chatgpt", "DELETE", false)]
    [InlineData("/api/backups", "GET", true)]
    [InlineData("/api/backups", "POST", true)]
    [InlineData("/api/backups/upload", "POST", true)]
    [InlineData("/api/backups/00000000-0000-0000-0000-000000000001/restore", "POST", true)]
    [InlineData("/api/mcp-access", "GET", false)]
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
