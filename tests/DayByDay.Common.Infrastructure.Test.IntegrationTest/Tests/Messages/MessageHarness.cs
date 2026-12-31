using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Host.Extensions;
using DayByDay.Api.Host.Sync;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Email;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Messages.Business.Conversation.Gmail;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Sms;
using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Twilio;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// The settings of an admin, with the built-in defaults for everything that a test does not change.
internal sealed class MessageTestSettings : IVariables
{
    private readonly ConcurrentDictionary<string, string> saved = new();

    public string this[string name]
    {
        set =>
            saved[name] = Variables.Find(name)!.Seed(value)
                ?? throw new ArgumentException($"{name} cannot be {value}.");
    }

    public string Get(string name) => saved.GetValueOrDefault(name, Variables.Find(name)!.Default);

    public string Source(string name) => saved.ContainsKey(name) ? "database" : "default";
}

// Where a request comes from and when its person signed in.
internal sealed class SmsTestCaller : ISmsCaller
{
    public string? Address { get; set; } = "192.0.2.10";
    public DateTimeOffset? SignedInUtc { get; set; }
}

// Everything that the host writes to its log.
internal sealed class MessageTestLog : ILoggerProvider, ILogger
{
    private readonly StringBuilder lines = new();

    public string Text
    {
        get
        {
            lock (lines)
            {
                return lines.ToString();
            }
        }
    }

    public ILogger CreateLogger(string category) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel level) => true;

    public void Log<TState>(
        LogLevel level,
        EventId id,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter
    )
    {
        lock (lines)
        {
            lines
                .Append(level)
                .Append(' ')
                .AppendLine(formatter(state, exception))
                .AppendLine(exception?.ToString());
        }
    }

    public void Dispose() { }
}

// Messages over a whole installation: every feature of the host, a database of its own with the grants that an installation
// has, the worker of the host and a clock that the test moves. In simulation the provider of text messages is the simulator
// of DayByDay, and in live mode it is the real adapter in front of a fake Twilio. Email always goes through the real adapter
// in front of a fake Gmail. Postbox is there when a test adds it. OpenAI is always a fake that says what the test tells it to
// say.
internal sealed class MessageHarness : IAsyncDisposable
{
    public const string Zone = "America/Toronto";

    // A Monday, ten in the morning in Toronto.
    public static readonly DateTimeOffset Morning = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    private readonly ServiceProvider services;
    private readonly MessageWorker worker;
    private readonly Action<IServiceCollection>? more;
    private readonly bool first;

    private MessageHarness(
        IsolatedDatabase database,
        MemoryObjectStore store,
        TestClock clock,
        MessageTestSettings settings,
        FakeTwilio twilio,
        FakeGmail gmail,
        FakePubSub pubsub,
        PostboxServer postbox,
        FakeConnections connections,
        OpenAiFake openai,
        string installation,
        Action<IServiceCollection>? more,
        bool first
    )
    {
        this.first = first;
        this.more = more;
        OpenAi = openai;
        Database = database;
        Store = store;
        Clock = clock;
        Settings = settings;
        Twilio = twilio;
        Gmail = gmail;
        PubSub = pubsub;
        Postbox = postbox;
        Connections = connections;
        var collection = new ServiceCollection()
            .AddLogging(logging => logging.SetMinimumLevel(LogLevel.Debug).AddProvider(Log))
            .AddHttpContextAccessor()
            .AddSingleton(database.Source)
            .AddSingleton<IObjectStore>(store)
            .AddFeatures()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IVariables>(settings)
            .AddSingleton<IUserSessions>(new BrowserSessions(clock))
            .AddSingleton<ISmsCaller>(Caller)
            .AddSingleton<IOpenAiService>(openai)
            .AddSingleton(new SmsInstallation(installation))
            .AddSingleton(
                new TwilioOptions(
                    FakeTwilio.Account,
                    FakeTwilio.Key,
                    FakeTwilio.Secret,
                    FakeTwilio.Signing,
                    FakeTwilio.Hostname
                )
            )
            .AddScoped(provider => connections.Of(provider.GetRequiredService<ICurrentUser>()))
            .AddSingleton(postbox)
            .AddSingleton(new GmailPush(settings, FakeGmail.Hostname))
            .AddSingleton(new GmailPushToken(new HttpClient(pubsub, disposeHandler: false), clock))
            .Configure<HttpClientFactoryOptions>(nameof(TwilioSms), options =>
                options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = twilio)
            )
            .Configure<HttpClientFactoryOptions>(nameof(GmailProvider), options =>
                options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = gmail)
            );
        more?.Invoke(collection);
        services = collection.BuildServiceProvider();
        worker = new(
            services.GetRequiredService<IServiceScopeFactory>(),
            services.GetRequiredService<IUserWork>(),
            NullLogger<MessageWorker>.Instance
        );
    }

    // More adds something to the installation, such as another provider.
    public static async Task<MessageHarness> Start(
        PlanningDatabase database,
        string mode = SmsModes.Simulation,
        Action<IServiceCollection>? more = null
    )
    {
        var clock = new TestClock(Morning);
        var settings = new MessageTestSettings { [Variables.SmsMode] = mode };
        var app = new MessageHarness(
            await database.Isolated(),
            new MemoryObjectStore(clock),
            clock,
            settings,
            new FakeTwilio { Now = () => clock.Now },
            new FakeGmail { Now = () => clock.Now },
            new FakePubSub { Now = () => clock.Now },
            new PostboxServer(() => clock.Now),
            new FakeConnections(),
            new OpenAiFake(),
            "first",
            more,
            true
        );
        await app.Tick(maintain: true);
        return app;
    }

    // Live mode with everything on and verified, over the fake Twilio.
    public static async Task<MessageHarness> StartLive(PlanningDatabase database)
    {
        var app = await Start(database, SmsModes.Live);
        app.Settings[Variables.SmsVerifyService] = FakeTwilio.Verify;
        app.Settings[Variables.SmsLiveReminders] = "1";
        app.Settings[Variables.SmsLiveActions] = "1";
        app.Settings[Variables.SmsLiveParticipants] = "1";
        app.Settings[Variables.SmsLiveReplies] = "1";
        app.Settings[Variables.SmsLiveResponsibility] = "1";
        return app;
    }

    // Another process over the same data, such as a second worker, or an installation that the data was copied to.
    public MessageHarness Another(string installation = "first") =>
        new(
            Database,
            Store,
            Clock,
            Settings,
            Twilio,
            Gmail,
            PubSub,
            Postbox,
            Connections,
            OpenAi,
            installation,
            more,
            false
        );

    public IsolatedDatabase Database { get; }
    public MemoryObjectStore Store { get; }
    public TestClock Clock { get; }
    public MessageTestSettings Settings { get; }
    public SmsTestCaller Caller { get; } = new();
    public FakeTwilio Twilio { get; }
    public FakeGmail Gmail { get; }
    public FakePubSub PubSub { get; }
    public PostboxServer Postbox { get; }
    public FakeConnections Connections { get; }
    public OpenAiFake OpenAi { get; }
    public MessageTestLog Log { get; } = new();

    public async ValueTask DisposeAsync()
    {
        worker.Dispose();
        await services.DisposeAsync();
        if (first)
        {
            PubSub.Dispose();
            await Database.DisposeAsync();
        }
    }

    // ---- the worker and the clock ----

    public Task Tick(bool maintain = false)
    {
        // Work is never done in the same moment as what caused it.
        Clock.Advance(TimeSpan.FromMilliseconds(1));
        return worker.Once(maintain, CancellationToken.None);
    }

    // The time passes in one step, and then the worker looks once.
    public async Task Pass(TimeSpan time)
    {
        Clock.Advance(time);
        await Tick(maintain: true);
    }

    // Long enough for a simulated message to be sent and delivered.
    public async Task Settle()
    {
        for (var tick = 0; tick < 4; tick++)
        {
            await Pass(MessageWorker.Tick);
        }
    }

    // ---- people ----

    public MessageOwner User(bool encrypted = true)
    {
        var id = Guid.NewGuid();
        PlanningDatabase.AddUser(Database.Source, id, encrypted);
        return new(this, id);
    }

    // What an assistant may do when the user approved everything that is about messages.
    private static readonly string[] Everything =
    [
        McpScopes.Reprocess,
        McpScopes.EmailRead,
        McpScopes.EmailWrite,
        McpScopes.EmailSend,
        McpScopes.SmsRead,
        McpScopes.SmsWrite,
        McpScopes.SmsSend,
        McpScopes.PlanningRead,
        McpScopes.PlanningWrite,
        McpScopes.MemoryRead,
        McpScopes.MemoryWrite,
    ];

    // One request of one user, from the web app or from an assistant, which has every permission unless the test names some. A
    // little time passes with each one, so what happened later is also later in the database.
    public async Task<T> As<TService, T>(
        Guid user,
        Func<TService, Task<T>> act,
        string? agent = null,
        params string[] scopes
    )
        where TService : notnull
    {
        Clock.Advance(TimeSpan.FromMilliseconds(1));
        using var scope = services.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var claims = new List<Claim> { new(RequestUser.Claim, user.ToString("D")) };
        if (agent != null)
        {
            claims.Add(new(RequestUser.AgentClaim, agent));
            claims.AddRange(
                (scopes.Length == 0 ? Everything : scopes).Select(scope => new Claim(
                    RequestUser.ScopeClaim,
                    scope
                ))
            );
        }
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new(new ClaimsIdentity(claims, "test")),
        };
        try
        {
            return await act(scope.ServiceProvider.GetRequiredService<TService>());
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    // An admin. Nothing of what they do here needs the rows of a user.
    private readonly Lazy<Guid> admin = new(Guid.NewGuid);

    public Task<T> Admin<T>(Func<ISmsAdminService, Task<T>> act)
    {
        PlanningDatabase.AddUser(Database.Source, admin.Value);
        return As(admin.Value, act);
    }

    public Guid AdminId => admin.Value;

    // The number as the provider's webhook sees it: no user and no session.
    public async Task<T> Machine<TService, T>(Func<TService, Task<T>> act)
        where TService : notnull
    {
        Clock.Advance(TimeSpan.FromMilliseconds(1));
        using var scope = services.CreateScope();
        return await act(scope.ServiceProvider.GetRequiredService<TService>());
    }

    // ---- numbers ----

    public Task<Guid> SimulatedLine(string label = "Pilot") =>
        Admin(service => service.CreateLine(new(LineEntry.Simulated, label, null, null, null), default));

    // A number that an admin set up at Twilio, with its registration and its opt-out answers checked.
    public async Task<Guid> TwilioLine(string number = "+16045550200", string service = FakeTwilio.Service)
    {
        var id = await Admin(admin =>
            admin.CreateLine(
                new(LineEntry.Twilio, "Pilot", number, FakeTwilio.NewSid("PN"), service),
                default
            )
        );
        await Admin(admin =>
            admin.UpdateLine(
                id,
                new(1, "Pilot", LineEntry.Active, LineEntry.Approved, "Synthetic evidence 1", true),
                default
            )
        );
        return id;
    }

    public Task Assign(Guid line, MessageOwner owner, bool suspended = false) =>
        Admin(service => service.AssignLine(line, new(owner.Id, suspended), default));

    // An account with a simulated number of its own, a connected phone and every choice on.
    public async Task<MessageOwner> Owner(string phone)
    {
        var owner = User();
        await Assign(await SimulatedLine(), owner);
        await owner.Connect(phone);
        return owner;
    }

    // The same in live mode, with a number of the fake Twilio.
    public async Task<MessageOwner> LiveOwner(string phone, string number = "+16045550200")
    {
        var owner = User();
        await Assign(await TwilioLine(number), owner);
        await owner.Connect(phone, FakeTwilio.PasscodeOfTheProvider);
        return owner;
    }

    public static async Task<ApiErrorException> Refused(string code, int status, Func<Task> act)
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(act);
        Assert.Equal((code, status), (error.Message, error.Status));
        return error;
    }

    // ---- what the provider sends ----

    // A text message from a phone, signed as Twilio signs it.
    public Task<bool> Receive(
        string from,
        string text,
        string to = "+16045550200",
        string? sid = null,
        string? optOut = null,
        string service = FakeTwilio.Service,
        Action<Dictionary<string, string>>? change = null
    )
    {
        var fields = Inbound(from, text, to, sid, optOut, service);
        change?.Invoke(fields);
        return Machine<ISmsWebhookService, bool>(webhook =>
            webhook.Receive(Callback(SmsWebhook.InboundPath, fields), default)
        );
    }

    public static Dictionary<string, string> Inbound(
        string from,
        string text,
        string to = "+16045550200",
        string? sid = null,
        string? optOut = null,
        string service = FakeTwilio.Service
    )
    {
        sid ??= FakeTwilio.NewSid();
        var fields = new Dictionary<string, string>
        {
            ["ToCountry"] = "CA",
            ["SmsMessageSid"] = sid,
            ["NumMedia"] = "0",
            ["SmsSid"] = sid,
            ["SmsStatus"] = "received",
            ["Body"] = text,
            ["To"] = to,
            ["MessagingServiceSid"] = service,
            ["NumSegments"] = "1",
            ["MessageSid"] = sid,
            ["AccountSid"] = FakeTwilio.Account,
            ["From"] = from,
            ["ApiVersion"] = "2010-04-01",
        };
        if (optOut != null)
        {
            fields["OptOutType"] = optOut;
        }
        return fields;
    }

    // A status of one attempt, signed as Twilio signs it.
    public Task<bool> Report(FakeTwilio.Message message, string status, int? error = null)
    {
        message.Status = status;
        message.Error = error;
        var fields = Status(message, status, error);
        return Machine<ISmsWebhookService, bool>(webhook =>
            webhook.Report(
                Callback(SmsWebhook.StatusPrefix + message.Reference, fields) with
                {
                    Reference = message.Reference,
                },
                default
            )
        );
    }

    public static Dictionary<string, string> Status(
        FakeTwilio.Message message,
        string status,
        int? error = null
    )
    {
        var fields = new Dictionary<string, string>
        {
            ["SmsSid"] = message.Sid,
            ["SmsStatus"] = status,
            ["MessageStatus"] = status,
            ["To"] = message.To,
            ["MessagingServiceSid"] = message.ServiceSid!,
            ["MessageSid"] = message.Sid,
            ["AccountSid"] = FakeTwilio.Account,
            ["From"] = message.From,
            ["ApiVersion"] = "2010-04-01",
        };
        if (error != null)
        {
            fields["ErrorCode"] = $"{error}";
        }
        return fields;
    }

    public static SmsCallback Callback(string path, Dictionary<string, string> fields) =>
        new(
            [.. fields],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["X-Twilio-Signature"] = FakeTwilio.Sign($"https://{FakeTwilio.Hostname}{path}", fields),
            }
        );

    // An admin set up the notices of new mail.
    public void Watch()
    {
        Settings[Variables.GmailTopic] = FakePubSub.Topic;
        Settings[Variables.GmailSubscription] = FakePubSub.Subscription;
        Settings[Variables.GmailServiceAccount] = FakePubSub.Account;
    }

    // The service says that a mailbox changed, and the worker looks.
    public async Task Notice(string address = MessageOwner.Address)
    {
        Assert.True(await Notice(FakePubSub.Notice(address), PubSub.Token()));
        await Tick();
    }

    public Task<bool> Notice(EmailPushRequestDto request, string? authorization) =>
        Machine<IEmailWebhookService, bool>(service => service.Receive(request, authorization, default));

    // The next regular look at every mailbox, with everything that follows from it.
    public Task Look() => Pass(TimeSpan.FromMinutes(5));

    // ---- what is stored ----

    public MessagesDbContext Db(Guid user = default)
    {
        var db = PlanningDatabase.MessagesContext(Database.Source);
        db.UserScope = user;
        return db;
    }

    // One message that goes to a phone, opened with the key of its user.
    public sealed record Letter(
        Guid Id,
        string To,
        string Leg,
        string Kind,
        string State,
        string? Reason,
        string Text,
        Guid? Thread
    );

    // Everything that was written to a phone for this user, oldest first.
    public async Task<Letter[]> Letters(Guid user)
    {
        var key = (await TestKeys.Stored(Database.Source).Get(user, default))!;
        await using var db = Db(user);
        var rows = await db
            .Dispatches.Join(
                db.Messages,
                order => order.Id,
                item => item.Id,
                (order, item) => new { order, item }
            )
            .OrderBy(pair => pair.item.CreatedUtc)
            .ThenBy(pair => pair.order.CreatedUtc)
            .ToArrayAsync();
        return
        [
            .. rows.Select(pair => new Letter(
                pair.item.Id,
                key.OpenRecipient(pair.order.Id, pair.order.Recipient),
                pair.item.Leg,
                pair.item.Kind,
                pair.item.State,
                pair.item.Reason,
                key.OpenBody(pair.item.Id, pair.item.Body),
                pair.item.ConversationId
            )),
        ];
    }

    // What one entry of the log changed.
    public async Task<ActivityChangeDto[]> Changes(Guid user, Guid entry) =>
        (
            await As<IActivityService, ActivityPageDto>(user, service =>
                service.List(0, 1, null, null, null, entry, default, includeChanges: true)
            )
        )
            .Items.Single()
            .Changes!;

    public Task<ActivityPageDto> Activity(Guid user) =>
        As<IActivityService, ActivityPageDto>(user, service =>
            service.List(0, 100, null, null, null, null, default, includeChanges: true)
        );
}
