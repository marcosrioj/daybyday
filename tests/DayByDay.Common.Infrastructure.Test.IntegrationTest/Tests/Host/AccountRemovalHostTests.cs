using System.Net;
using System.Net.Http.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Constants;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Storage;
using DayByDay.Security.Business.Session.Abstractions;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using HostProgram = DayByDay.Api.Host.Program;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// A member removes their own account through the real host: the sign-in cookie, the CSRF header, the member route gate
// and every module's eraser, over a disposable database. Google is a fixture and nothing leaves the machine.
[Collection("planning")]
public sealed class AccountRemovalHostTests(PlanningDatabase database) : IAsyncLifetime
{
    private const string Local = "localhost:7443";
    private const string MachineHost = "mcp.example.test";
    private const string Public = "daybyday.marcoslima.ca";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();
    private readonly MemoryObjectStore store = new();
    private readonly GoogleConnectionTests.Provider provider = new();
    private readonly HttpClient client = new(
        new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
        }
    );
    private IsolatedDatabase own = null!;
    private static readonly ErrorLog Errors = new();
    private WebApplication app = null!;

    public async Task InitializeAsync()
    {
        // A database of its own, so the member cap and the hourly sign-up limit see only this test's people.
        own = await database.Isolated();
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                ApplicationName = typeof(HostProgram).Assembly.GetName().Name,
                WebRootPath = root.CreateSubdirectory("wwwroot").FullName,
            }
        );
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(Errors);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var machine = new Machine(root.FullName);
        File.WriteAllText(Path.Combine(root.FullName, "owner-email"), GoogleConnectionTests.Email);
        File.WriteAllText(Path.Combine(root.FullName, "wwwroot", "index.html"), "public shell");
        var grants = new GoogleGrantStore(machine, root.FullName);
        builder
            .Services.AddSingleton(machine)
            .AddSingleton(own.Source)
            .AddSingleton(new McpIngress(MachineHost, Public))
            .AddSingleton(
                new OAuthOptions { Issuer = $"https://{MachineHost}", AuthorizeBase = $"https://{Public}" }
            )
            .AddSingleton<IObjectStore>(store)
            .AddFeatures()
            .AddWebServices()
            .AddSingleton<TimeProvider>(TimeProvider.System)
            .AddSingleton<IGoogleConnection>(services => new GoogleConnection(
                grants,
                TimeProvider.System,
                new HttpClient(provider),
                services.GetRequiredService<IUserDirectory>(),
                services.GetRequiredService<IGoogleGrantVault>()
            ));
        app = builder.Build();
        app.Use(
            (context, next) =>
            {
                if (context.Request.Host.Value == Local)
                {
                    context.Request.Scheme = "https";
                }
                return next(context);
            }
        );
        HostProgram.ConfigurePipeline(app);
        await app.StartAsync();
        client.BaseAddress = new Uri(app.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        await own.DisposeAsync();
        root.Delete(true);
    }

    private async Task<HttpResponseMessage> Send(
        string path,
        int expected,
        string? cookie = null,
        string? csrf = null,
        object? body = null,
        string method = "GET"
    )
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Host = Local;
        if (cookie != null)
        {
            request.Headers.Add("Cookie", cookie);
        }
        if (csrf != null)
        {
            request.Headers.Add("X-CSRF", csrf);
            request.Headers.Add("Origin", "https://" + Local);
        }
        if (body != null)
        {
            request.Content = JsonContent.Create(body);
        }
        var response = await client.SendAsync(request);
        Assert.True(
            (int)response.StatusCode == expected,
            $"{method} {path.Split('?')[0]} returned {(int)response.StatusCode}, expected {expected}: {await response.Content.ReadAsStringAsync()} {Errors.Text}"
        );
        return response;
    }

    private static string CookieOf(HttpResponseMessage response, string name) =>
        response
            .Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith(name + "=", StringComparison.Ordinal))
            .Split(';')[0];

    private sealed record Browser(string Cookies, string Csrf);

    // Signs in through the fixture provider, as the owner (setup) or as the person whose email the provider reports.
    private async Task<Browser> SignIn(bool owner, string? email = null)
    {
        using var first = await Send("/api/session", 200);
        var status = (
            await first.Content.ReadFromJsonAsync<DayByDay.Models.Security.Dtos.Session.SessionDto>()
        )!;
        var anti = SessionCookies.Anti + "=" + status.Csrf;
        provider.PersonEmail = email;
        provider.PersonSubject = email == null ? null : "sub-" + email;
        using var begin = await Send(
            "/api/session" + (owner ? "/setup" : "/login"),
            200,
            anti,
            status.Csrf,
            owner
                ? new { clientId = GoogleConnectionTests.Client, clientSecret = "fixture-secret" }
                : new { returnTo = "/#/questions" },
            "POST"
        );
        var state = provider.Record(
            (await begin.Content.ReadFromJsonAsync<string>())!,
            "https://" + Local,
            login: !owner
        );
        var binding = CookieOf(begin, SessionCookies.Google + state);
        using var done = await Send($"{SessionCookies.Callback}?state={state}&code={state}", 302, binding);
        var session = CookieOf(done, SessionCookies.Owner);
        return new(session + "; " + anti, status.Csrf);
    }

    [PlanningFact]
    public async Task AMemberRemovesTheirAccountThroughTheRealPipelineAndTheOwnerKeepsEverything()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var owner = await SignIn(owner: true);
        var email = $"member-{Guid.NewGuid():N}@example.test";
        var member = await SignIn(owner: false, email);

        // Each person writes through the same routes. The member's rows carry the member's ID, the owner's the owner's.
        foreach (var (who, name) in new[] { (owner, "Owner"), (member, "Member") })
        {
            await Send(
                "/api/questions",
                201,
                who.Cookies,
                who.Csrf,
                new
                {
                    question = name + " question?",
                    answer = "Yes.",
                    tags = new[] { name },
                },
                "POST"
            );
            await Send(
                "/api/planning/google-tasks",
                200,
                who.Cookies,
                who.Csrf,
                new
                {
                    listId = "@default",
                    title = name + " task",
                    description = "",
                    dueDate = (string?)null,
                    completed = false,
                },
                "POST"
            );
        }
        // The member reaches only what the member gate lists, so the owner's user list is closed to them.
        await Send("/api/users", 200, owner.Cookies);
        using (var closed = await Send("/api/users", 403, member.Cookies))
        {
            Assert.Contains("owner_only", await closed.Content.ReadAsStringAsync());
        }
        // The owner's Admin area is closed to a member, whatever the method, and open to the owner.
        foreach (var path in new[] { "/api/admin/overview", "/api/admin/variables", "/api/admin/storage" })
        {
            await Send(path, 200, owner.Cookies);
            using var denied = await Send(path, 403, member.Cookies);
            Assert.Contains("owner_only", await denied.Content.ReadAsStringAsync());
        }
        foreach (
            var (path, method) in new[]
            {
                ("/api/admin/variables/DAY_SIGNUP", "PUT"),
                ("/api/admin/variables/DAY_SIGNUP", "DELETE"),
                ("/api/admin/storage/attachments/move", "POST"),
                ("/api/admin/storage/attachments/sweep", "POST"),
            }
        )
        {
            using var denied = await Send(
                path,
                403,
                member.Cookies,
                member.Csrf,
                new { value = "0" },
                method
            );
            Assert.Contains("owner_only", await denied.Content.ReadAsStringAsync());
        }
        // The owner saves a variable with the CSRF header only, and the sign-up page's setting follows at once.
        await Send("/api/admin/variables/DAY_SIGNUP", 403, owner.Cookies, null, new { value = "1" }, "PUT");
        await Send(
            "/api/admin/variables/DAY_SIGNUP",
            200,
            owner.Cookies,
            owner.Csrf,
            new { value = "1" },
            "PUT"
        );
        await Send("/api/admin/variables/DAY_SIGNUP", 200, owner.Cookies, owner.Csrf, null, "DELETE");
        var id = await MemberId(email);
        // The member's archive and an attachment file stand in for what the store holds for them.
        await store.Put(BackupKeys.Prefix(id) + "marker", "private"u8.ToArray(), null, default);
        await store.Put(AttachmentKeys.For(id, Guid.NewGuid()), "private"u8.ToArray(), null, default);
        Assert.Equal(1, await Rows(id));
        var ownerRows = await Rows(OwnerUser.OwnerId);

        // Nothing is removed without the CSRF header, the right confirmation and the member's own session.
        await Send("/api/account/removal", 403, member.Cookies, null, new { confirmation = email }, "POST");
        await Send("/api/account/removal", 401, null, null, new { confirmation = email }, "POST");
        using (
            var wrong = await Send(
                "/api/account/removal",
                422,
                member.Cookies,
                member.Csrf,
                new { confirmation = "someone@example.test" },
                "POST"
            )
        )
        {
            Assert.Contains("invalid_confirmation", await wrong.Content.ReadAsStringAsync());
        }
        using (
            var theOwner = await Send(
                "/api/account/removal",
                409,
                owner.Cookies,
                owner.Csrf,
                new { confirmation = GoogleConnectionTests.Email },
                "POST"
            )
        )
        {
            Assert.Contains("owner_cannot_be_changed", await theOwner.Content.ReadAsStringAsync());
        }
        Assert.Equal(1, await Rows(id));

        using var removed = await Send(
            "/api/account/removal",
            200,
            member.Cookies,
            member.Csrf,
            new { confirmation = " " + email.ToUpperInvariant() + " " },
            "POST"
        );
        Assert.Equal("true", (await removed.Content.ReadAsStringAsync()).Trim());

        // The session ended with the account, and every module's rows and files went with it.
        await Send("/api/questions", 401, member.Cookies);
        Assert.Equal(0, await Rows(id));
        Assert.Empty(await Leftovers(id));
        Assert.Empty(await store.List(BackupKeys.Prefix(id), default));
        Assert.Empty(await store.List(AttachmentKeys.Prefix(id), default));
        await using (var security = PlanningDatabase.SecurityContext(own.Source))
        {
            Assert.False(await security.Users.AnyAsync(user => user.Id == id));
        }
        // The owner's data and session were not touched.
        Assert.Equal(ownerRows, await Rows(OwnerUser.OwnerId));
        await Send("/api/questions", 200, owner.Cookies);
    }

    // Regression: the real host never registered IUserSessions, so disabling and removing a member answered 500
    // "unexpected" in production while the unit tests, which bring their own sessions, passed.
    [PlanningFact]
    public async Task TheOwnerDisablesEnablesAndRemovesAMemberThroughTheRealPipeline()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var owner = await SignIn(owner: true);
        var email = $"member-{Guid.NewGuid():N}@example.test";
        var member = await SignIn(owner: false, email);
        await Send(
            "/api/questions",
            201,
            member.Cookies,
            member.Csrf,
            new
            {
                question = "Member question?",
                answer = "Yes.",
                tags = new[] { "Member" },
            },
            "POST"
        );
        var id = await MemberId(email);

        // Disabling ends the member's session at once and refuses their next sign-in.
        using (
            var disabled = await Send(
                $"/api/users/{id}/disabled?value=true",
                200,
                owner.Cookies,
                owner.Csrf,
                null,
                "POST"
            )
        )
        {
            Assert.Equal("true", (await disabled.Content.ReadAsStringAsync()).Trim());
        }
        await Send("/api/questions", 401, member.Cookies);
        await Send($"/api/users/{id}/disabled?value=false", 200, owner.Cookies, owner.Csrf, null, "POST");
        var again = await SignIn(owner: false, email);
        await Send("/api/questions", 200, again.Cookies);

        // Removing erases the member's rows in every module, ends their session and leaves the owner alone.
        var ownerRows = await Rows(OwnerUser.OwnerId);
        await Send($"/api/users/{id}", 403, owner.Cookies, null, null, "DELETE");
        using (var removed = await Send($"/api/users/{id}", 200, owner.Cookies, owner.Csrf, null, "DELETE"))
        {
            Assert.Equal("true", (await removed.Content.ReadAsStringAsync()).Trim());
        }
        await Send("/api/questions", 401, again.Cookies);
        Assert.Equal(0, await Rows(id));
        Assert.Empty(await Leftovers(id));
        Assert.Equal(ownerRows, await Rows(OwnerUser.OwnerId));
        await Send("/api/questions", 200, owner.Cookies);
    }

    // A sync run that is already going when an account is removed must be told to stop and be waited for, or it could
    // write planning rows after the erasers ran and leave them behind with no account to reach them.
    [PlanningFact]
    public async Task RemovingAMemberStopsAndWaitsForTheirRunInFlightBeforeErasing()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var owner = await SignIn(owner: true);
        var email = $"member-{Guid.NewGuid():N}@example.test";
        var member = await SignIn(owner: false, email);
        await Send(
            "/api/questions",
            201,
            member.Cookies,
            member.Csrf,
            new
            {
                question = "Member question?",
                answer = "Yes.",
                tags = new[] { "Member" },
            },
            "POST"
        );
        var id = await MemberId(email);

        var run = app.Services.GetRequiredService<IUserWork>().Enter(id);
        var removal = Send($"/api/users/{id}", 200, owner.Cookies, owner.Csrf, null, "DELETE");
        for (var wait = 0; wait < 100 && !run.Paused.IsCancellationRequested; wait++)
        {
            await Task.Delay(50);
        }
        // The run was told to stop, and nothing is erased while it is still going.
        Assert.True(run.Paused.IsCancellationRequested);
        await Task.Delay(300);
        Assert.False(removal.IsCompleted);
        Assert.NotEqual(0, await Rows(id));

        // The run writes one more row on its way out, as a sync run would. The erasers still remove it.
        await using (var db = PlanningDatabase.Context(own.Source))
        {
            db.SyncCursors.Add(
                new SyncCursorEntry
                {
                    UserId = id,
                    Name = "tasks",
                    Value = "late",
                    UpdatedUtc = DateTimeOffset.UtcNow,
                }
            );
            await db.SaveChangesAsync();
        }
        run.Dispose();
        (await removal).Dispose();
        Assert.Empty(await Leftovers(id));
        Assert.Equal(0, await Rows(id));
    }

    // Every table that names a user holds nothing of this one. The tables come from the database itself, so a module
    // added later that stores user rows without an eraser is caught here too.
    private async Task<string[]> Leftovers(Guid user)
    {
        await using var connection = await own.Source.OpenConnectionAsync();
        var tables = new List<string>();
        await using (var find = connection.CreateCommand())
        {
            find.CommandText = """
                SELECT c.table_schema || '.' || c.table_name
                FROM information_schema.columns c
                JOIN information_schema.tables t
                  ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
                WHERE c.column_name = 'user_id' AND c.table_schema IN ('security', 'knowledge', 'planning')
                ORDER BY 1
                """;
            await using var reader = await find.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }
        }
        Assert.Contains("planning.tasks", tables);
        Assert.Contains("knowledge.questions", tables);
        var left = new List<string>();
        foreach (var table in tables)
        {
            await using var count = connection.CreateCommand();
            count.CommandText = $"SELECT count(*) FROM {table} WHERE user_id = @user";
            count.Parameters.AddWithValue("user", user);
            if ((long)(await count.ExecuteScalarAsync())! > 0)
            {
                left.Add(table);
            }
        }
        return [.. left];
    }

    private async Task<Guid> MemberId(string email)
    {
        await using var security = PlanningDatabase.SecurityContext(own.Source);
        return await security.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
    }

    // How many questions, tasks and lists the user holds, and nothing else, so the count shows an erase or a leak.
    private async Task<int> Rows(Guid user)
    {
        await using var knowledge = PlanningDatabase.KnowledgeContext(own.Source);
        knowledge.UserScope = user;
        await using var planning = PlanningDatabase.Context(own.Source);
        var questions = await knowledge.Questions.CountAsync();
        var tasks = await planning.Tasks.CountAsync(row => row.UserId == user);
        var lists = await planning.TaskLists.CountAsync(row => row.UserId == user);
        return questions == 0 && tasks == 0 && lists == 0 ? 0
            : questions == 1 && tasks == 1 && lists == 1 ? 1
            : questions * 100 + tasks * 10 + lists;
    }
}

// Keeps the errors the host logged, so a failure says why. Nothing is printed.
internal sealed class ErrorLog : ILoggerProvider, ILogger
{
    private readonly List<string> lines = [];

    public string Text
    {
        get
        {
            lock (lines)
            {
                return string.Join(" | ", lines.TakeLast(2));
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter
    )
    {
        if (logLevel >= LogLevel.Information)
        {
            lock (lines)
            {
                lines.Add(formatter(state, exception) + " " + exception?.ToString());
            }
        }
    }

    public void Dispose() { }
}
