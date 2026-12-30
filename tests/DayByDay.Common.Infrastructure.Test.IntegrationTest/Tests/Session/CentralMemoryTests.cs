using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

// Whether DayByDay is a user's central memory: the answer of each connection, the question that asks again after a no, the
// user's own rules, and the read of the questions and answers that a confirmed assistant needs before it writes.
[Collection("planning")]
public sealed class CentralMemoryTests(PlanningDatabase database)
{
    private static readonly CancellationToken None = CancellationToken.None;

    private sealed class Server : IAsyncDisposable
    {
        private readonly NpgsqlDataSource source;
        private readonly ServiceProvider services;

        public Server(NpgsqlDataSource source)
        {
            this.source = source;
            PlanningDatabase.AddUser(source, User.UserId);
            services = new ServiceCollection()
                .AddSingleton(source)
                .AddSingleton<TimeProvider>(Clock)
                .AddSingleton(new OAuthOptions { AuthorizeBase = "https://day.example.test" })
                .AddActivityBusiness()
                .AddSingleton<ICurrentUser>(User)
                .AddMediatR(config => config.RegisterServicesFromAssemblyContaining<OAuthOptions>())
                .BuildServiceProvider();
        }

        public AgentUser User { get; } = new(Guid.NewGuid());
        public TestClock Clock { get; } = new(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));

        public async Task<T> OAuth<T>(Func<IOAuthService, Task<T>> use)
        {
            await using var scope = services.CreateAsyncScope();
            return await use(scope.ServiceProvider.GetRequiredService<IOAuthService>());
        }

        public async Task<T> Access<T>(Func<IMcpAccessService, Task<T>> use)
        {
            await using var scope = services.CreateAsyncScope();
            return await use(scope.ServiceProvider.GetRequiredService<IMcpAccessService>());
        }

        public Task<string?> Ask(Guid id, bool form = true) =>
            OAuth(service => service.AskCentralMemory(id, form, None));

        public Task<bool> Answer(Guid id, bool confirmed) =>
            OAuth(service => service.AnswerCentralMemory(id, confirmed, None));

        public async Task<OAuthConnectionDto> Connection(Guid id) =>
            (await OAuth(service => service.Connections(None))).Items.Single(item => item.Id == id);

        // The audit of this user, oldest first.
        public async Task<string[]> Audit() =>
            [
                .. (await OAuth(service => service.Audit(None)))
                    .Items.Reverse()
                    .Select(item => $"{item.Event} {item.Detail}"),
            ];

        public SecurityDbContext Db()
        {
            var db = PlanningDatabase.SecurityContext(source);
            db.UserScope = User.UserId;
            return db;
        }

        public async Task<Guid> Connect(bool? answer = null, DateTimeOffset? asked = null)
        {
            var id = Guid.NewGuid();
            await using var db = Db();
            db.OAuthGrants.Add(
                new OAuthGrantEntry
                {
                    Id = id,
                    ClientId = "client",
                    UserId = User.UserId,
                    Scopes = McpScopes.MemoryRead,
                    Resource = "https://mcp.example.test",
                    CreatedUtc = Clock.Now,
                    CentralMemory = answer,
                    CentralMemoryAskedUtc = asked,
                }
            );
            await db.SaveChangesAsync();
            return id;
        }

        public async Task Log(string action, string agent, string status = "succeeded", string source = "mcp")
        {
            await using var db = Db();
            db.Activity.Add(
                new ActivityEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = User.UserId,
                    Source = source,
                    Agent = agent,
                    Action = action,
                    Status = status,
                    Target = "",
                    Detail = "",
                    Outcome = "",
                    StartedUtc = Clock.Now,
                }
            );
            await db.SaveChangesAsync();
        }

        public Task Erase() => services.GetRequiredService<IUserDataEraser>().Erase(User.UserId, None);

        public ValueTask DisposeAsync() => services.DisposeAsync();
    }

    private sealed class AgentUser(Guid id) : ICurrentUser
    {
        public Guid UserId => id;
        public string? Agent { get; set; } = "Muse";
    }

    [PlanningFact]
    public async Task AConnectionWithoutAnAnswerIsAskedOnceADay()
    {
        await using var server = new Server(database.Source!);
        var id = await server.Connect();

        var question = await server.Ask(id);
        Assert.StartsWith("Is DayByDay your central memory", question);
        Assert.Contains("look in Memory, your saved questions and answers,", question);
        Assert.DoesNotContain("You said no before.", question);
        Assert.Null(await server.Ask(id));

        server.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Null(await server.Ask(id));
        server.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull(await server.Ask(id));

        // Silence is not an answer.
        Assert.Null((await server.Connection(id)).CentralMemory);
        Assert.Equal(["memory_asked form", "memory_asked form"], await server.Audit());
    }

    [PlanningTheory]
    [InlineData(null)]
    [InlineData(7)]
    [InlineData(30)]
    [InlineData(90)]
    public async Task ANoIsAskedAboutAgainAfterTheDaysTheUserChose(int? chosen)
    {
        await using var server = new Server(database.Source!);
        var id = await server.Connect(false, server.Clock.Now);
        // A user who never chose is asked after 30 days.
        var days = chosen ?? 30;
        if (chosen != null)
        {
            await server.Access(service => service.SaveSettings(new("", days), None));
        }

        server.Clock.Advance(TimeSpan.FromDays(days));
        Assert.Null(await server.Ask(id));
        server.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(
            "Is DayByDay your central memory for this assistant? You said no before. With a yes, what you tell this "
                + "assistant is saved in Memory, your questions and answers, so your other assistants with permission "
                + "to read them know it too. This adds no permission.",
            await server.Ask(id)
        );
        // The no holds until there is another answer, and the question waits its turn again.
        server.Clock.Advance(TimeSpan.FromDays(days));
        Assert.Null(await server.Ask(id));
        Assert.False((await server.Connection(id)).CentralMemory);
        server.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Contains("You said no before.", await server.Ask(id, form: false));
    }

    [PlanningTheory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(30)]
    [InlineData(90)]
    public async Task AYesIsNeverAskedAboutAgain(int days)
    {
        await using var server = new Server(database.Source!);
        await server.Access(service => service.SaveSettings(new("", days), None));
        var id = await server.Connect(false, server.Clock.Now);
        await server.OAuth(service => service.SetCentralMemory(id, new(true), None));
        var answered = server.Clock.Now;

        server.Clock.Advance(TimeSpan.FromDays(1000));
        Assert.Null(await server.Ask(id));
        Assert.Null(await server.Ask(id, form: false));
        Assert.False(await server.Answer(id, false));
        var connection = await server.Connection(id);
        Assert.Equal((true, answered), (connection.CentralMemory, connection.CentralMemoryAskedUtc));

        // The user changes it in Settings, and from then on it is a no like any other.
        await server.OAuth(service => service.SetCentralMemory(id, new(false), None));
        server.Clock.Advance(TimeSpan.FromDays(91));
        Assert.Equal(days == 0, await server.Ask(id) == null);
    }

    [PlanningFact]
    public async Task NeverHoldsOnlyForANo()
    {
        await using var server = new Server(database.Source!);
        await server.Access(service => service.SaveSettings(new("", 0), None));
        var refused = await server.Connect(false, server.Clock.Now);
        var open = await server.Connect(null, server.Clock.Now);
        server.Clock.Advance(TimeSpan.FromDays(1000));
        Assert.Null(await server.Ask(refused));
        Assert.NotNull(await server.Ask(open));
    }

    [PlanningFact]
    public async Task TwoCallsAtOnceAskOneTime()
    {
        await using var server = new Server(database.Source!);
        var id = await server.Connect();
        var start = new TaskCompletionSource();
        var all = Enumerable
            .Range(0, 8)
            .Select(_ =>
                Task.Run(async () =>
                {
                    await start.Task;
                    return await server.Ask(id);
                })
            )
            .ToArray();
        start.SetResult();
        Assert.Single(await Task.WhenAll(all), question => question != null);
        Assert.Single(await server.Audit());
    }

    [PlanningTheory]
    [InlineData(true, "memory_confirmed form")]
    [InlineData(false, "memory_declined form")]
    public async Task AFormIsAnsweredOnceAndWithin15Minutes(bool answer, string logged)
    {
        await using var server = new Server(database.Source!);
        var id = await server.Connect();
        // Nothing was asked, so there is nothing to answer.
        Assert.False(await server.Answer(id, answer));

        await server.Ask(id);
        server.Clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
        Assert.False(await server.Answer(id, answer));
        Assert.Null((await server.Connection(id)).CentralMemory);

        server.Clock.Advance(TimeSpan.FromDays(1));
        await server.Ask(id);
        server.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.True(await server.Answer(id, answer));
        var saved = await server.Connection(id);
        Assert.Equal((answer, server.Clock.Now), (saved.CentralMemory, saved.CentralMemoryAskedUtc));
        Assert.Equal(logged, (await server.Audit())[^1]);

        // The form has its answer. The same one sent again, or another one, changes nothing.
        server.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(await server.Answer(id, !answer));
        Assert.Equal(answer, (await server.Connection(id)).CentralMemory);
    }

    [PlanningFact]
    public async Task OfTwoAnswersAtOnceOneCounts()
    {
        await using var server = new Server(database.Source!);
        var id = await server.Connect();
        await server.Ask(id);
        server.Clock.Advance(TimeSpan.FromSeconds(5));
        var results = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(index => Task.Run(() => server.Answer(id, index % 2 == 0)))
        );
        Assert.Single(results, result => result);
        Assert.Equal(2, (await server.Audit()).Length);
    }

    [PlanningFact]
    public async Task AnAssistantWithoutAFormPassesTheQuestionOnAndCannotAnswerIt()
    {
        await using var server = new Server(database.Source!);
        var id = await server.Connect();
        var asked = await server.Ask(id, form: false);
        Assert.Contains("https://day.example.test/#/settings/mcp", asked);
        Assert.Contains("You cannot answer for them.", asked);
        Assert.Equal(["memory_asked chat"], await server.Audit());

        // Only a form that was sent takes an answer over the connection. This question is answered in Settings.
        server.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.False(await server.Answer(id, true));
        Assert.True(await server.OAuth(service => service.SetCentralMemory(id, new(true), None)));
        Assert.True((await server.Connection(id)).CentralMemory);
        Assert.Equal(["memory_asked chat", "memory_confirmed settings"], await server.Audit());
    }

    [PlanningFact]
    public async Task AnAnswerInSettingsClosesAFormThatIsStillOpen()
    {
        await using var server = new Server(database.Source!);
        var id = await server.Connect();
        await server.Ask(id);
        server.Clock.Advance(TimeSpan.FromMinutes(1));
        await server.OAuth(service => service.SetCentralMemory(id, new(false), None));
        server.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.False(await server.Answer(id, true));
        Assert.False((await server.Connection(id)).CentralMemory);
    }

    [PlanningFact]
    public async Task OnlyTheUserOfAnOpenConnectionReachesItsAnswer()
    {
        await using var server = new Server(database.Source!);
        await using var other = new Server(database.Source!);
        var id = await server.Connect();
        await server.Ask(id);
        other.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.False(await other.Answer(id, true));
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            other.OAuth(service => service.SetCentralMemory(id, new(true), None))
        );
        Assert.Equal(("oauth_connection_missing", 404), (missing.Message, missing.Status));
        other.Clock.Advance(TimeSpan.FromDays(2));
        Assert.Null(await other.Ask(id));

        await server.OAuth(service => service.Disconnect(id, None));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.OAuth(service => service.SetCentralMemory(id, new(true), None))
        );
        await using var db = server.Db();
        Assert.Null((await db.OAuthGrants.SingleAsync(row => row.Id == id)).CentralMemory);
    }

    [PlanningFact]
    public async Task RulesAreBoundedPlainTextWithoutCredentials()
    {
        await using var server = new Server(database.Source!);
        Assert.Equal(new("", 30), await server.Access(service => service.Settings(None)));

        await server.Access(service =>
            service.SaveSettings(new(" Speak French.\r\nKeep it short. ", 7), None)
        );
        Assert.Equal(
            new("Speak French.\nKeep it short.", 7),
            await server.Access(service => service.Settings(None))
        );
        await server.Access(service => service.SaveSettings(new(new string('r', 600), 7), None));

        foreach (
            var (rules, days, code) in new[]
            {
                (new string('r', 601), 7, "invalid_rules"),
                ("Tab\there", 7, "invalid_rules"),
                ("Null\0", 7, "invalid_rules"),
                ("password: hunter2", 7, "invalid_rules"),
                ("Bearer " + new string('a', 64), 7, "invalid_rules"),
                ("Fine", 8, "invalid_interval"),
                ("Fine", -1, "invalid_interval"),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                server.Access(service => service.SaveSettings(new(rules, days), None))
            );
            Assert.Equal((code, 422), (error.Message, error.Status));
        }
        Assert.Equal(new(new string('r', 600), 7), await server.Access(service => service.Settings(None)));
    }

    [PlanningFact]
    public async Task RulesBelongToOneUserAndEachChangeIsLogged()
    {
        await using var server = new Server(database.Source!);
        await using var other = new Server(database.Source!);
        await server.Access(service => service.SaveSettings(new("Speak French.", 0), None));
        // Another user has rules of their own.
        Assert.Equal("", (await other.Access(service => service.Settings(None))).Rules);

        // Saving the same settings again is not a change.
        await server.Access(service => service.SaveSettings(new("Speak French.", 0), None));
        await using var db = server.Db();
        var entry = await db.Activity.AsNoTracking().SingleAsync();
        (await TestKeys.Stored(database.Source!).Get(server.User.UserId, None)).Open(entry);
        Assert.Equal(
            ("mcp_settings_update", "web", "assistants"),
            (entry.Action, entry.Source, entry.Target)
        );
        Assert.Contains("Speak French.", entry.ChangesJson);
        Assert.Contains("30 days", entry.ChangesJson);
        Assert.Contains("Never", entry.ChangesJson);
    }

    [PlanningFact]
    public async Task OnlyARecentReadOfTheQuestionsByThisAssistantCounts()
    {
        await using var server = new Server(database.Source!);
        await using var other = new Server(database.Source!);
        Task<bool> Read() => server.Access(service => service.HasReadMemory(None));

        // The other reads open tasks, mail or the names of tags, and a write is no read.
        foreach (
            var action in new[]
            {
                "today_context",
                "search_all",
                "changes_since",
                "tasks_list",
                "question_tags",
                "question_create",
                "question_update",
            }
        )
        {
            await server.Log(action, "Muse");
        }
        await server.Log("questions_list", "Muse", "failed");
        await server.Log("questions_list", "Muse", "started");
        await server.Log("questions_list", "Muse", source: "web");
        await server.Log("questions_list", "Other");
        await other.Log("questions_list", "Muse");
        Assert.False(await Read());

        foreach (var action in new[] { "questions_list", "question_get" })
        {
            await server.Log(action, "Muse");
            Assert.True(await Read());
            server.Clock.Advance(TimeSpan.FromMinutes(60));
            Assert.True(await Read());
            server.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.False(await Read());
        }
    }

    [PlanningFact]
    public async Task RemovingTheAccountRemovesTheRulesTheAnswersAndTheirAudit()
    {
        await using var server = new Server(database.Source!);
        var id = await server.Connect();
        await server.Ask(id);
        await server.Access(service => service.SaveSettings(new("Speak French.", 7), None));
        await server.Erase();
        await using var db = server.Db();
        var user = server.User.UserId;
        Assert.False(await db.OAuthGrants.AnyAsync(row => row.UserId == user));
        Assert.False(await db.UserDocuments.AnyAsync(row => row.UserId == user));
        Assert.False(await db.OAuthAudit.AnyAsync(row => row.UserId == user));
    }
}
