using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Knowledge.Common.Persistence.Extensions;
using DayByDay.Security.Business.Session.Encryption;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Business.Session.Users.Commands.SignInUser;
using DayByDay.Security.Business.Session.Users.Service;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using DayByDay.Security.Common.Persistence.Extensions;
using MediatR;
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
        public Server(NpgsqlDataSource source, bool signup, int maxUsers = 0, int perHour = 0)
        {
            Sessions = new Sessions();
            Spy = new Spy();
            Clock = new TestClock(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
            User = new TestUser(Guid.NewGuid());
            services = new ServiceCollection()
                .AddSingleton(source)
                .AddSingleton<TimeProvider>(Clock)
                .AddSingleton<ICurrentUser>(User)
                .AddSingleton(
                    new UserOptions
                    {
                        SignupOpen = signup,
                        MaxUsers = maxUsers,
                        SignupsPerHour = perHour,
                    }
                )
                .AddSingleton<IUserSessions>(Sessions)
                .AddSingleton<IChangeLog>(Log)
                .AddSingleton<IUserDataEraser>(Spy)
                .AddSingleton<IUserDataEraser, UserEraser>()
                .AddSingleton<IUserDataEraser, KnowledgeEraser>()
                .AddSecurityPersistence()
                .AddKnowledgePersistence()
                .AddMediatR(config => config.RegisterServicesFromAssemblyContaining<UserService>())
                .AddSingleton(GrantCipher.FromEnvironment())
                .AddSingleton<UserKeys>()
                .AddSingleton<IUserDirectory, UserDirectory>()
                .AddScoped<IUserService, UserService>()
                .BuildServiceProvider();
        }

        public TestClock Clock { get; }
        public TestUser User { get; }
        public Sessions Sessions { get; }
        public PlanningChangeLog Log { get; } = new();
        public Spy Spy { get; }
        public IUserDirectory Directory => services.GetRequiredService<IUserDirectory>();

        public async Task<Guid> SignIn(string provider, string subject, string email)
        {
            await using var scope = services.CreateAsyncScope();
            return await scope
                .ServiceProvider.GetRequiredService<ISender>()
                .Send(new SignInUserCommand(provider, subject, email));
        }

        public IUserService Users =>
            services.CreateScope().ServiceProvider.GetRequiredService<IUserService>();

        public void Dispose() => services.Dispose();
    }

    private static string Subject() => "sub-" + Guid.NewGuid().ToString("N");

    private static string Email() => $"person-{Guid.NewGuid():N}@example.test";

    private static Task<Guid> SignIn(Server server, string? subject = null, string? email = null) =>
        server.SignIn("google", subject ?? Subject(), email ?? Email());

    // The way the first admin is made: whoever has access to the database sets the role.
    private static async Task MakeAdmin(NpgsqlDataSource source, Guid id)
    {
        await using var db = PlanningDatabase.SecurityContext(source);
        await db
            .Users.Where(user => user.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.Role, UserRoles.Admin));
    }

    [PlanningFact]
    public async Task TheFirstPersonIsAUserLikeEveryoneElseAndAnyProviderIdentifiesThem()
    {
        await using var own = await database.Isolated();
        using var server = new Server(own.Source, signup: true);
        var subject = Subject();
        var first = await SignIn(server, subject, "First@Example.test");
        Assert.Equal(
            new UserProfile("first@example.test", UserRoles.User),
            await server.Directory.Find(first, default)
        );

        // The same subject at another provider is a different account, and its address must be free.
        var other = await server.SignIn("other", subject, Email());
        Assert.NotEqual(first, other);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.SignIn("other", Subject(), "first@example.test")
        );
        Assert.Null(await server.Directory.Find(Guid.NewGuid(), default));
    }

    // The guide says that what an admin does to an account is in the activity of that admin.
    [PlanningFact]
    public async Task BlockingAndRemovingSomeoneIsInTheActivityOfTheAdmin()
    {
        using var server = new Server(database.Source!, signup: true);
        var person = await SignIn(server);
        Assert.True(await server.Users.Disable(person, true, default));
        Assert.True(await server.Users.Disable(person, true, default));
        Assert.True(await server.Users.Disable(person, false, default));
        Assert.True(await server.Users.Remove(person, default));
        Assert.Equal(
            [
                ("user_access", new FieldChange("access", "allowed", "blocked")),
                ("user_access", new FieldChange("access", "blocked", "allowed")),
                ("user_remove", new FieldChange("account", "active", null)),
            ],
            server.Log.Entries.Select(entry => (entry.Action, entry.Changes.Single()))
        );
        Assert.All(server.Log.Entries, entry => Assert.Equal($"user={person:D}", entry.Target));

        // Somebody who leaves has no activity any more.
        server.Log.Entries.Clear();
        var email = Email();
        server.User.UserId = await SignIn(server, email: email);
        Assert.True(await server.Users.RemoveAccount(new(email), default));
        Assert.Empty(server.Log.Entries);
    }

    [PlanningFact]
    public async Task ANewAddressAtTheProviderIsFollowedUnlessSomeoneElseHasIt()
    {
        using var server = new Server(database.Source!, signup: true);
        var subject = Subject();
        var id = await SignIn(server, subject);
        var renamed = Email();
        Assert.Equal(id, await SignIn(server, subject, renamed));
        Assert.Equal(renamed, (await server.Directory.Find(id, default))!.Email);

        var taken = Email();
        await SignIn(server, email: taken);
        Assert.Equal(id, await SignIn(server, subject, taken));
        Assert.Equal(renamed, (await server.Directory.Find(id, default))!.Email);
    }

    [PlanningFact]
    public async Task AnAdminGivesAndTakesTheRoleAndTheLastOneAlwaysStays()
    {
        await using var own = await database.Isolated();
        using var server = new Server(own.Source, signup: true);
        var admin = await SignIn(server);
        var user = await SignIn(server);
        await MakeAdmin(own.Source, admin);

        foreach (
            var refused in new Func<Task>[]
            {
                () => server.Users.SetRole(admin, UserRoles.User, default),
                () => server.Users.Disable(admin, true, default),
                () => server.Users.Remove(admin, default),
            }
        )
        {
            var last = await Assert.ThrowsAsync<ApiErrorException>(refused);
            Assert.Equal(("last_admin", 409), (last.Message, last.Status));
        }
        Assert.Empty(server.Spy.Erased);
        Assert.Empty(server.Sessions.Revoked);

        Assert.True(await server.Users.SetRole(user, UserRoles.Admin, default));
        Assert.True(await server.Users.SetRole(user, UserRoles.Admin, default));
        Assert.Equal(UserRoles.Admin, (await server.Directory.Find(user, default))!.Role);
        Assert.True(await server.Users.SetRole(admin, UserRoles.User, default));
        Assert.Equal(2, server.Log.Entries.Count(entry => entry.Action == "user_role"));

        // A disabled admin does not count as the one who is left.
        await server.Users.SetRole(admin, UserRoles.Admin, default);
        await server.Users.Disable(admin, true, default);
        await Assert.ThrowsAsync<ApiErrorException>(() => server.Users.Remove(user, default));

        foreach (
            var (id, role, code) in new[]
            {
                (user, "owner", "invalid_role"),
                (Guid.NewGuid(), "user", "user_missing"),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                server.Users.SetRole(id, role, default)
            );
            Assert.Equal(code, error.Message);
        }
    }

    [PlanningFact]
    public async Task TwoAdminsCannotStepDownAtTheSameMoment()
    {
        await using var own = await database.Isolated();
        using var server = new Server(own.Source, signup: true);
        var pair = new[] { await SignIn(server), await SignIn(server) };
        foreach (var id in pair)
        {
            await MakeAdmin(own.Source, id);
        }
        var results = await Task.WhenAll(
            pair.Select(async id =>
            {
                try
                {
                    return await server.Users.SetRole(id, UserRoles.User, default);
                }
                catch (ApiErrorException error) when (error.Message == "last_admin")
                {
                    return false;
                }
            })
        );
        Assert.Single(results, result => result);
    }

    [PlanningFact]
    public async Task ClosedSignupDeniesUnknownPeopleAndOpenSignupCreatesUsers()
    {
        var subject = Subject();
        var email = Email();
        using (var closed = new Server(database.Source!, signup: false))
        {
            await Assert.ThrowsAsync<ApiErrorException>(() => SignIn(closed, subject, email));
        }
        using var open = new Server(database.Source!, signup: true);
        var id = await SignIn(open, subject, email);
        Assert.Equal(id, await SignIn(open, subject, email));
        // A second Google account never takes over an email another user already holds.
        await Assert.ThrowsAsync<ApiErrorException>(() => SignIn(open, Subject(), email));
        // Known users still sign in after sign-up closes.
        using var closedAgain = new Server(database.Source!, signup: false);
        Assert.Equal(id, await SignIn(closedAgain, subject, email));
    }

    [PlanningFact]
    public async Task SignupStopsAtTheUserCapAndRemovingAUserFreesAPlace()
    {
        // A database of its own, so the cap counts only the people this test makes.
        await using var own = await database.Isolated();
        await using var db = PlanningDatabase.SecurityContext(own.Source);
        using var server = new Server(own.Source, signup: true, maxUsers: 1);
        var subject = Subject();
        var email = Email();
        var first = await SignIn(server, subject, email);
        var full = await Assert.ThrowsAsync<ApiErrorException>(() => SignIn(server, Subject(), Email()));
        Assert.Equal(("signup_full", 403), (full.Message, full.Status));
        // Nothing was recorded for the refused person, and the user who is already in is not affected.
        Assert.Equal(1, await db.Users.CountAsync());
        Assert.Equal(first, await SignIn(server, subject, email));

        Assert.True(await server.Users.Remove(first, default));
        Assert.NotEqual(first, await SignIn(server, Subject(), Email()));
    }

    [PlanningFact]
    public async Task SignupsInOneHourAreLimitedAndTheWindowSlidesOn()
    {
        // A database of its own, so the hour holds only the people this test makes.
        await using var own = await database.Isolated();
        using var limited = new Server(own.Source, signup: true, perHour: 1);
        await SignIn(limited, Subject(), Email());
        var busy = await Assert.ThrowsAsync<ApiErrorException>(() => SignIn(limited, Subject(), Email()));
        Assert.Equal(("signup_limited", 429), (busy.Message, busy.Status));
        limited.Clock.Advance(TimeSpan.FromMinutes(61));
        await SignIn(limited, Subject(), Email());
    }

    [PlanningFact]
    public async Task AUserRemovesTheirOwnAccountAfterTypingTheirEmail()
    {
        using var server = new Server(database.Source!, signup: true);
        var email = Email();
        var id = await SignIn(server, Subject(), email);
        var other = await SignIn(server, Subject(), Email());

        // Only their own email confirms.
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
    }

    [PlanningFact]
    public async Task DisablingAUserBlocksSignInAndEndsTheirSessions()
    {
        using var server = new Server(database.Source!, signup: true);
        var subject = Subject();
        var email = Email();
        var id = await SignIn(server, subject, email);

        Assert.True(await server.Users.Disable(id, true, default));
        Assert.Contains(id, server.Sessions.Revoked);
        Assert.Null(await server.Directory.Find(id, default));
        await Assert.ThrowsAsync<ApiErrorException>(() => SignIn(server, subject, email));

        Assert.True(await server.Users.Disable(id, false, default));
        Assert.Equal(id, await SignIn(server, subject, email));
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
    public async Task RemovingAUserErasesTheirDataAndLeavesEveryoneElsesAlone()
    {
        using var server = new Server(database.Source!, signup: true);
        var keep = await SignIn(server, Subject(), Email());
        var drop = await SignIn(server, Subject(), Email());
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
