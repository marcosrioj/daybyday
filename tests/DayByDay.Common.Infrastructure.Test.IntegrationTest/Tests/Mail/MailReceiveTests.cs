using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Controllers;
using DayByDay.Mail.Business.Message.Extensions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

public sealed class MailReceiveTests : IDisposable
{
    private const string Host = "daybyday.example.test";
    private const string Audience = "https://" + Host + "/api/mail/push";
    private const string Account = "daybyday-push@sample-project.iam.gserviceaccount.com";
    private const string Topic = "projects/sample-project/topics/daybyday-mail";
    private const string Subscription = "projects/sample-project/subscriptions/daybyday-push";
    private static readonly Guid Someone = Guid.NewGuid();
    private readonly MemoryDocuments documents = new();
    private readonly RSA key = RSA.Create(2048);
    private readonly MailClock clock = new(new DateTimeOffset(2026, 12, 18, 20, 0, 0, TimeSpan.Zero));
    private readonly GmailFake gmail = new();
    private readonly OpenAiFake openai = new();
    private readonly PlannerFake planner = new();
    private readonly ActivityFake activity = new();
    private readonly MailCredentials credentials = new();
    private readonly PushSettings push = new();
    private readonly MemoryVault vault = new();
    private readonly ServiceProvider services;
    private readonly IMailService service;
    private readonly MailStore store;
    private int certificateFetches;

    public MailReceiveTests()
    {
        store = new MailStore(documents, Someone);
        push.Values["ENV_GMAIL_TOPIC"] = Topic;
        push.Values["ENV_GMAIL_SUBSCRIPTION"] = Subscription;
        push.Values["ENV_GMAIL_SERVICE_ACCOUNT"] = Account;
        Connect(Someone, "user@example.test");
        services = new ServiceCollection()
            .AddMessageBusiness()
            .AddSingleton<IUserDocuments>(documents)
            .AddSingleton(store)
            .AddScoped<ActingUser>()
            .AddSingleton<IIntegrationVault>(vault)
            .AddSingleton(push.At(Host))
            .AddSingleton(new PushToken(new HttpClient(new Certificates(this)), clock))
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IHttpClientFactory>(gmail)
            .AddSingleton<IMailCredentials>(credentials)
            .AddSingleton<IOpenAiService>(openai)
            .AddSingleton<ITasksService>(planner)
            .AddSingleton<ICalendarService>(planner)
            .AddHttpContextAccessor()
            .AddScoped<OperationContext>()
            .AddSingleton<IActivityService>(activity)
            .BuildServiceProvider();
        service = services.CreateScope().ServiceProvider.GetRequiredService<IMailService>();
        gmail.Other = request =>
            request.RequestUri!.AbsolutePath switch
            {
                "/gmail/v1/users/me/watch" => GmailFake.Reply(
                    new
                    {
                        historyId = "100",
                        expiration = clock.GetUtcNow().AddDays(7).ToUnixTimeMilliseconds().ToString(),
                    }
                ),
                "/gmail/v1/users/me/stop" => new HttpResponseMessage(HttpStatusCode.NoContent),
                "/gmail/v1/users/me/profile" => GmailFake.Reply(
                    new { emailAddress = "user@example.test", historyId = "900" }
                ),
                _ => new HttpResponseMessage(HttpStatusCode.InternalServerError),
            };
    }

    public void Dispose()
    {
        services.Dispose();
        key.Dispose();
    }

    private sealed class Certificates(MailReceiveTests test) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Assert.Equal("https://www.googleapis.com/oauth2/v3/certs", request.RequestUri!.AbsoluteUri);
            test.certificateFetches++;
            var parameters = test.key.ExportParameters(false);
            return Task.FromResult(
                GmailFake.Reply(
                    new
                    {
                        keys = new[]
                        {
                            new
                            {
                                kty = "RSA",
                                kid = "fixture",
                                alg = "RS256",
                                use = "sig",
                                n = Base64UrlEncoder.Encode(parameters.Modulus),
                                e = Base64UrlEncoder.Encode(parameters.Exponent),
                            },
                        },
                    }
                )
            );
        }
    }

    private void Connect(Guid user, string email) =>
        vault
            .Save(user, new("google", email, email, "client", "refresh", [Capabilities.Mail]), default)
            .GetAwaiter()
            .GetResult();

    // Where a Gmail mailbox was reviewed up to.
    private static ulong? At(MailStore mailbox) =>
        mailbox.Read().Position is { } text ? GoogleMail.HistoryPosition.Parse(text).Start : null;

    private static string? Page(MailStore mailbox) =>
        mailbox.Read().Resume is { } text ? GoogleMail.HistoryPosition.Parse(text).PageToken : null;

    private string Token(
        string audience = Audience,
        string email = Account,
        bool verified = true,
        int minutes = 5
    )
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return "Bearer "
            + new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(
                new SecurityTokenDescriptor
                {
                    Issuer = "https://accounts.google.com",
                    Audience = audience,
                    IssuedAt = now.AddMinutes(-1),
                    NotBefore = now.AddMinutes(-1),
                    Expires = now.AddMinutes(minutes),
                    Claims = new Dictionary<string, object>
                    {
                        ["email"] = email,
                        ["email_verified"] = verified,
                        ["sub"] = "1234567890",
                    },
                    SigningCredentials = new SigningCredentials(
                        new RsaSecurityKey(key) { KeyId = "fixture" },
                        SecurityAlgorithms.RsaSha256
                    ),
                }
            );
    }

    private static MailPushRequestDto Push(
        ulong history,
        string email = "user@example.test",
        string subscription = Subscription
    ) =>
        new(
            new MailPushMessageDto(
                Convert.ToBase64String(
                    Encoding.UTF8.GetBytes(
                        JsonSerializer.Serialize(new { emailAddress = email, historyId = history })
                    )
                ),
                "1"
            ),
            subscription
        );

    private async Task Configure(bool triage = true)
    {
        Assert.True(
            await service.Configure(
                new MailSettingsRequestDto(triage, "sample-list", "America/Vancouver"),
                default
            )
        );
        Assert.True(await service.Watch(default));
    }

    private static (int Checked, int Skipped, int Ignored, int Created, int Failed, string? Error) Review(
        MailStatusDto status
    ) =>
        (
            status.LastChecked,
            status.LastSkipped,
            status.LastIgnored,
            status.LastCreated,
            status.LastFailed,
            status.LastError
        );

    private void History(params string[] ids) =>
        gmail.History = request =>
        {
            var query = QueryHelpers.ParseQuery(request.RequestUri!.Query);
            Assert.Equal("100", query["startHistoryId"].ToString());
            Assert.Equal("INBOX", query["labelId"].ToString());
            return GmailFake.Reply(
                new
                {
                    history = ids.Select(id => new
                    {
                        messagesAdded = new[] { new { message = new { id } } },
                    }),
                    historyId = "120",
                }
            );
        };

    [Fact]
    public async Task OnlyAVerifiedPushForTheConfiguredSubscriptionStartsASync()
    {
        await Configure();
        string?[] rejected =
        [
            null,
            "Basic abc",
            Token(audience: "https://other.example.test/api/mail/push"),
            Token(email: "other@sample-project.iam.gserviceaccount.com"),
            Token(verified: false),
            Token(minutes: -2),
            Token()[..^4] + "AAAA",
        ];
        foreach (var authorization in rejected)
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                service.Receive(Push(110), authorization, default)
            );
            Assert.Equal(ApiErrorException.Denied.Status, error.Status);
        }
        var foreign = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Receive(
                Push(110, subscription: "projects/sample-project/subscriptions/other"),
                Token(),
                default
            )
        );
        Assert.Equal(403, foreign.Status);
        Assert.DoesNotContain(gmail.Calls, call => call.Contains("/history", StringComparison.Ordinal));
        Assert.Equal(1, certificateFetches);

        // A malformed or foreign notification is acknowledged without work.
        Assert.True(await service.Receive(new(new("not base64 json"), Subscription), Token(), default));
        Assert.True(await service.Receive(Push(110, "someone@example.test"), Token(), default));
        Assert.True(await service.Receive(Push(90), Token(), default));
        Assert.DoesNotContain(gmail.Calls, call => call.Contains("/history", StringComparison.Ordinal));
        Assert.Empty(await service.Notifications(default));
    }

    [Fact]
    public async Task ANotificationMarksItsRecordsAsMailAndNotAsAnAssistant()
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.Authorization = "Bearer synthetic";
        var accessor = new HttpContextAccessor { HttpContext = http };
        Assert.Equal("mcp", WriteSource.Of(accessor));
        var controller = new MailController(service) { ControllerContext = new() { HttpContext = http } };
        await Assert.ThrowsAsync<ApiErrorException>(() => controller.Receive(Push(110), default));
        Assert.Equal("mail", WriteSource.Of(accessor));
    }

    // Two people in one installation, each with their own mailbox.
    private sealed class Installation : IDisposable
    {
        public required ServiceProvider Services { get; init; }
        public required Person Ana { get; init; }
        public required Person Ben { get; init; }

        public void Dispose()
        {
            Ana.Scope.Dispose();
            Ben.Scope.Dispose();
            Services.Dispose();
        }
    }

    private sealed record Person(Guid Id, string Email, IServiceScope Scope, MailStore Store)
    {
        public IMailService Mail => Scope.ServiceProvider.GetRequiredService<IMailService>();
    }

    // A task list ID holds only the characters a provider or DayByDay would use.
    private static string List(string email) => email.Split('@')[0] + "-list";

    private async Task<Installation> Two(bool triage = false)
    {
        var emails = new Dictionary<Guid, string>
        {
            [Guid.NewGuid()] = "ana@example.test",
            [Guid.NewGuid()] = "ben@example.test",
        };
        var shared = new ServiceCollection()
            .AddMessageBusiness()
            .AddSingleton<IUserDocuments>(documents)
            .AddSingleton<IIntegrationVault>(vault)
            .AddScoped<ActingUser>()
            .AddScoped<ICurrentUser>(provider => new TestUser(
                provider.GetRequiredService<ActingUser>().Id ?? Guid.Empty
            ))
            .AddScoped<IMailCredentials>(provider => new MailCredentials(
                emails.GetValueOrDefault(provider.GetRequiredService<ICurrentUser>().UserId)
            ))
            .AddSingleton(push.At(Host))
            .AddSingleton(new PushToken(new HttpClient(new Certificates(this)), clock))
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IHttpClientFactory>(gmail)
            .AddSingleton<IOpenAiService>(openai)
            .AddSingleton<ITasksService>(planner)
            .AddSingleton<ICalendarService>(planner)
            .AddHttpContextAccessor()
            .AddScoped<OperationContext>()
            .AddSingleton<IActivityService>(activity)
            .AddSingleton(Work)
            .AddSingleton<IUserWork>(Work)
            .BuildServiceProvider();
        var people = new List<Person>();
        foreach (var (id, email) in emails)
        {
            Connect(id, email);
            var scope = shared.CreateScope();
            scope.ServiceProvider.GetRequiredService<ActingUser>().Id = id;
            var person = new Person(id, email, scope, new MailStore(documents, id));
            await person.Mail.Configure(new(triage, List(email), "America/Toronto"), default);
            Assert.True(await person.Mail.Watch(default));
            people.Add(person);
        }
        return new()
        {
            Services = shared,
            Ana = people[0],
            Ben = people[1],
        };
    }

    // A notice arrives in a request that acts for nobody.
    private async Task<bool> Notice(Installation two, ulong history, string email)
    {
        using var scope = two.Services.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<IMailService>()
            .Receive(Push(history, email), Token(), default);
    }

    [Fact]
    public async Task ANotificationIsReviewedAsTheUserWhoConnectedThatMailboxAndNobodyElse()
    {
        using var two = await Two(triage: true);
        var status = await two.Ben.Mail.Status(default);
        Assert.Equal(
            ("google", "ben@example.test", true, true),
            (status.Provider, status.Email, status.PushConfigured, status.Watching)
        );
        gmail.Messages["m1"] = GmailFake.Message(
            "m1",
            "billing@example.test",
            "Invoice",
            "Pay by Christmas Eve."
        );
        openai.Outputs.Enqueue(
            """{"decision":"task","reason":"A bill is due.","title":"Pay the sample invoice","notes":"","date":"2026-12-24","start_time":null,"end_time":null,"location":null}"""
        );
        History("m1");

        // A notification for a mailbox nobody connected is acknowledged without work.
        Assert.True(await Notice(two, 120, "stranger@example.test"));
        Assert.DoesNotContain(gmail.Calls, call => call.Contains("/history", StringComparison.Ordinal));

        Assert.True(await Notice(two, 120, "Ben@Example.test"));
        Assert.Equal(List("ben@example.test"), Assert.Single(planner.CreatedTasks).ListId);
        Assert.Single(openai.Prompts);
        Assert.Equal(120UL, At(two.Ben.Store));
        Assert.Equal(["m1"], two.Ben.Store.Read().Handled);
        Assert.Equal(
            "Pay the sample invoice",
            Assert.Single(await two.Ben.Mail.Notifications(default)).Title
        );
        Assert.Equal(100UL, At(two.Ana.Store));
        Assert.Empty(await two.Ana.Mail.Notifications(default));

        // Removing one person's documents leaves the other's.
        documents.DeleteAll(two.Ben.Id);
        Assert.Null(two.Ben.Store.Read().Position);
        Assert.Empty(two.Ben.Store.Notifications());
        Assert.True(two.Ana.Store.Read().TriageEnabled);
    }

    private BackupGate Work { get; } = new(TimeSpan.FromSeconds(10));

    // A mailbox window is work of its user. A restore of that user waits for the window and refuses a notice that
    // arrives meanwhile, so Pub/Sub delivers it again later. Another user's mailbox is not held back.
    [Fact]
    public async Task ARestoreOfOneUserWaitsForTheirMailboxWindowAndHoldsBackOnlyTheirNotices()
    {
        using var two = await Two();

        using var entered = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        var calls = 0;
        gmail.History = request =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.Release();
                release.Wait(TimeSpan.FromSeconds(30));
            }
            return GmailFake.Reply(new { history = Array.Empty<object>(), historyId = "120" });
        };

        // Ben's window is open when Ben's restore begins, so the restore waits for it.
        var window = Task.Run(() => Notice(two, 120, "ben@example.test"));
        Assert.True(await entered.WaitAsync(TimeSpan.FromSeconds(10)));
        var restore = Work.BeginRestore(two.Ben.Id, default);
        await Task.Delay(200);
        Assert.False(restore.IsCompleted);

        // Ana's notice is served and Ben's own is refused with a retryable answer.
        Assert.True(await Notice(two, 120, "ana@example.test").WaitAsync(TimeSpan.FromSeconds(10)));
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => Notice(two, 130, "ben@example.test"));
        Assert.Equal(("backup_busy", 503), (refused.Message, refused.Status));

        release.Set();
        // The window was told to stop when the restore began, so it ends with a retryable answer, not a half-done sync.
        var stopped = await Assert.ThrowsAsync<ApiErrorException>(() =>
            window.WaitAsync(TimeSpan.FromSeconds(10))
        );
        Assert.Equal(("backup_busy", 503), (stopped.Message, stopped.Status));
        using var held = await restore.WaitAsync(TimeSpan.FromSeconds(10));
        var during = await Assert.ThrowsAsync<ApiErrorException>(() => Notice(two, 130, "ben@example.test"));
        Assert.Equal("backup_busy", during.Message);
        Assert.True(await Notice(two, 130, "ana@example.test"));
        held.Dispose();
        Assert.True(await Notice(two, 130, "ben@example.test"));
    }

    [Fact]
    public async Task OneMailboxNeverOverlapsItselfButTwoMailboxesSyncAtTheSameTime()
    {
        using var two = await Two();

        // The first window to reach Gmail waits there, as a slow mailbox would. Every later one is answered at once.
        using var entered = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        var calls = 0;
        gmail.History = request =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.Release();
                release.Wait(TimeSpan.FromSeconds(30));
            }
            return GmailFake.Reply(new { history = Array.Empty<object>(), historyId = "120" });
        };

        var slow = Task.Run(() => Notice(two, 120, "ben@example.test"));
        Assert.True(await entered.WaitAsync(TimeSpan.FromSeconds(10)));

        // Ana's mailbox is not held back by Ben's.
        Assert.True(await Notice(two, 120, "ana@example.test").WaitAsync(TimeSpan.FromSeconds(10)));
        // Ben's own mailbox is busy, so Pub/Sub is asked to deliver the notice again.
        var busy = await Assert.ThrowsAsync<ApiErrorException>(() => Notice(two, 130, "ben@example.test"));
        Assert.Equal(("mail_sync_busy", 503), (busy.Message, busy.Status));

        release.Set();
        Assert.True(await slow.WaitAsync(TimeSpan.FromSeconds(10)));
        // Once the window ends the same mailbox is served again.
        Assert.True(await Notice(two, 130, "ben@example.test"));
    }

    [Fact]
    public async Task ASyncTriagesEachNewMessageOnceAndAdvancesTheCursor()
    {
        await Configure();
        gmail.Messages["m1"] = GmailFake.Message(
            "m1",
            "billing@example.test",
            "Invoice",
            "Pay by Christmas Eve."
        );
        gmail.Messages["m2"] = GmailFake.Message("m2", "news@example.test", "Digest", "Nothing to do.");
        // A message from the user's own address is skipped before OpenAI, like a test sent to oneself.
        gmail.Messages["m3"] = GmailFake.Message(
            "m3",
            "User <user@example.test>",
            "Interview",
            "Please book an interview."
        );
        openai.Outputs.Enqueue(
            """{"decision":"task","reason":"A bill is due.","title":"Pay the sample invoice","notes":"","date":"2026-12-24","start_time":null,"end_time":null,"location":null}"""
        );
        openai.Outputs.Enqueue(
            """{"decision":"ignore","reason":"Newsletter.","title":"","notes":"","date":null,"start_time":null,"end_time":null,"location":null}"""
        );
        History("m1", "m2", "m3", "m1");

        Assert.True(await service.Receive(Push(120), Token(), default));

        Assert.Single(planner.CreatedTasks);
        Assert.Equal(2, openai.Prompts.Count);
        Assert.Equal("Source: gmail: m1", Assert.Single(activity.Entries).Detail);
        var status = await service.Status(default);
        Assert.True(status.Watching);
        Assert.True(status.PushConfigured);
        // Each reviewed message is skipped, ignored, created from or failed.
        Assert.Equal((3, 1, 1, 1, 0, (string?)null), Review(status));
        Assert.Equal(120UL, At(store));
        Assert.Equal(["m1", "m2", "m3"], store.Read().Handled);

        // A later notification at or before the cursor is acknowledged without reading Gmail again.
        var calls = gmail.Calls.Count;
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.Equal(calls, gmail.Calls.Count);

        // A notification for a read or label change advances the cursor and keeps the last review.
        var reviewed = status.LastSyncUtc;
        clock.Now = clock.Now.AddMinutes(5);
        gmail.History = request =>
        {
            Assert.Equal(
                "120",
                QueryHelpers.ParseQuery(request.RequestUri!.Query)["startHistoryId"].ToString()
            );
            return GmailFake.Reply(new { history = Array.Empty<object>(), historyId = "130" });
        };
        Assert.True(await service.Receive(Push(130), Token(), default));
        status = await service.Status(default);
        Assert.Equal(reviewed, status.LastSyncUtc);
        // Each reviewed message is skipped, ignored, created from or failed.
        Assert.Equal((3, 1, 1, 1, 0, (string?)null), Review(status));
        Assert.Equal(130UL, At(store));
        var receipt = Assert.Single(await service.Notifications(default));
        Assert.Equal(("task", "sample-list", "task-1"), (receipt.Kind, receipt.ListId, receipt.RecordId));
        Assert.Equal("Pay the sample invoice", receipt.Title);
        Assert.Equal(reviewed, receipt.CreatedUtc);
        Assert.False(receipt.Read);
        Assert.DoesNotContain("Pay the sample invoice", documents.Read(Someone, "mail"));
    }

    [Fact]
    public async Task ConfirmedCreationsRetainReadStateEvenAfterDisconnection()
    {
        await Configure();
        Assert.Empty(await service.Notifications(default));
        gmail.Messages["visit"] = GmailFake.Message("visit", "desk@example.test", "Appointment", "Details");
        gmail.Messages["reply"] = GmailFake.Message("reply", "desk@example.test", "Reply", "Details");
        openai.Outputs.Enqueue(
            """{"decision":"event","reason":"Confirmed","title":"Studio visit","notes":"Private notes","date":"2026-12-22","start_time":null,"end_time":null,"location":null}"""
        );
        openai.Outputs.Enqueue(
            """{"decision":"task","reason":"Request","title":"Reply to Sam","notes":"Private notes","date":null,"start_time":null,"end_time":null,"location":null}"""
        );
        History("visit", "reply", "visit");
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.True(await service.Receive(Push(120), Token(), default));
        credentials.Email = null;

        var receipts = await service.Notifications(default);
        Assert.Equal(["Reply to Sam", "Studio visit"], receipts.Select(item => item.Title));
        var visit = receipts[1];
        Assert.Equal(("event", Assert.Single(planner.CreatedEvents).Id), (visit.Kind, visit.RecordId));
        Assert.Null(visit.ListId);
        Assert.NotEqual(Guid.Empty, visit.Id);
        Assert.NotEqual(receipts[0].Id, visit.Id);
        Assert.All(receipts, item => Assert.False(item.Read));
        var calls = gmail.Calls.Count;
        var read = new MailNotificationsReadRequestDto([visit.Id, visit.Id, Guid.NewGuid()]);
        Assert.True(await service.MarkNotificationsRead(read, default));
        Assert.True(await service.MarkNotificationsRead(read, default));
        var updated = store.Notifications();
        Assert.Equal([receipts[0], visit with { Read = true }], updated);
        Assert.Equal(calls, gmail.Calls.Count);
        Assert.Equal(2, openai.Prompts.Count);
        Assert.Equal(2, activity.Entries.Count);
        var stored = documents.Read(Someone, "notifications")!;
        Assert.DoesNotContain("desk@example.test", stored);
        Assert.DoesNotContain("Private notes", stored);
        Assert.DoesNotContain("Appointment", stored);
    }

    // A refusal such as the limit on events also answers 409, and it created nothing.
    [Theory]
    [InlineData(409)]
    [InlineData(503)]
    public async Task FailedCalendarEventsNeverGenerateACreationNotification(int status)
    {
        await Configure();
        gmail.Messages["visit"] = GmailFake.Message("visit", "desk@example.test", "Appointment", "Details");
        openai.Outputs.Enqueue(
            """{"decision":"event","reason":"Confirmed","title":"Studio visit","notes":"","date":"2026-12-22","start_time":null,"end_time":null,"location":null}"""
        );
        History("visit");
        planner.EventFailure = new ApiErrorException("calendar_problem", status);
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.Single(planner.CreatedEvents);
        Assert.Empty(await service.Notifications(default));
        Assert.Equal("failed", Assert.Single(activity.Entries).Status);
    }

    [Fact]
    public async Task ReadingNotificationsRequiresExplicitBoundedIdsAndHonoursCancellation()
    {
        Guid[][] invalid = [null!, [], [Guid.Empty], Enumerable.Repeat(Guid.NewGuid(), 101).ToArray()];
        foreach (var ids in invalid)
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                service.MarkNotificationsRead(new(ids), default)
            );
            Assert.Equal((422, "invalid_notification_ids"), (error.Status, error.Message));
        }
        var cancelled = new CancellationToken(canceled: true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.Notifications(cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.MarkNotificationsRead(new([Guid.NewGuid()]), cancelled)
        );
        Assert.Equal(0, documents.Count);
    }

    [Fact]
    public async Task OnlyTheLatestHundredDistinctCreationsRemainAndAnOlderReadCannotClearANewArrival()
    {
        var first = new MailNotificationDto(
            Guid.NewGuid(),
            "task",
            "Sample",
            "task-1",
            "list",
            clock.Now,
            false
        );
        store.UpdateNotifications(current => MailRules.Notify(current, first));
        for (var i = 2; i <= 100; i++)
        {
            store.UpdateNotifications(current =>
                MailRules.Notify(current, first with { Id = Guid.NewGuid(), RecordId = $"task-{i}" })
            );
        }
        var opened = await service.Notifications(default);
        Assert.Equal(100, opened.Length);
        var arrival = first with { Id = Guid.NewGuid(), RecordId = "task-101" };
        store.UpdateNotifications(current => MailRules.Notify(current, arrival));
        Assert.True(
            await service.MarkNotificationsRead(new(opened.Select(item => item.Id).ToArray()), default)
        );
        // A duplicate target or activity must never change what is unread.
        store.UpdateNotifications(current =>
            MailRules.Notify(current, opened[0] with { Id = Guid.NewGuid() })
        );
        store.UpdateNotifications(current =>
            MailRules.Notify(current, arrival with { RecordId = "another-task" })
        );
        var current = await service.Notifications(default);
        Assert.Equal(100, current.Length);
        Assert.Equal(arrival, current[0]);
        Assert.All(current.Skip(1), item => Assert.True(item.Read));
        Assert.DoesNotContain(current, item => item.Id == first.Id);
    }

    [Fact]
    public async Task InvalidNotificationDocumentsAreNeverExposed()
    {
        var item = new MailNotificationDto(
            Guid.NewGuid(),
            "task",
            "Sample",
            "task-1",
            "list",
            clock.Now,
            false
        );
        string[] invalid =
        [
            "[null]",
            "[]" + new string(' ', 512 * 1024),
            JsonSerializer.Serialize(Enumerable.Repeat(item, 101)),
            JsonSerializer.Serialize(new[] { item with { ListId = "@default" } }),
            JsonSerializer.Serialize(new[] { item with { Title = new string('x', 201) } }),
        ];
        foreach (var json in invalid)
        {
            documents.Write(Someone, "notifications", json);
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => service.Notifications(default));
            Assert.Equal((503, "mail_unavailable"), (error.Status, error.Message));
        }
    }

    [Fact]
    public async Task UnavailableNotificationStorageCannotTurnAConfirmedCreationIntoARetry()
    {
        await Configure();
        documents.Write(Someone, "notifications", "damaged");
        gmail.Messages["reply"] = GmailFake.Message("reply", "desk@example.test", "Reply", "Details");
        openai.Outputs.Enqueue(
            """{"decision":"task","reason":"Request","title":"Reply to Sam","notes":"","date":null,"start_time":null,"end_time":null,"location":null}"""
        );
        History("reply");
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.Single(planner.CreatedTasks);
        Assert.Equal((1, 0, 0, 1, 0, (string?)null), Review(await service.Status(default)));
        var creation = Assert.Single(activity.Entries);
        Assert.Equal("succeeded", creation.Status);
        Assert.Contains("notification could not be saved", creation.Outcome);
        var unavailable = await Assert.ThrowsAsync<ApiErrorException>(() => service.Notifications(default));
        Assert.Equal((503, "mail_unavailable"), (unavailable.Status, unavailable.Message));
        var update = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.MarkNotificationsRead(new([Guid.NewGuid()]), default)
        );
        Assert.Equal(503, update.Status);
        Assert.Equal("damaged", documents.Read(Someone, "notifications"));
    }

    [Fact]
    public async Task RedeliveryReachesMessage201AndNeverRepeatsAWrite()
    {
        await Configure();
        var ids = Enumerable.Range(1, 201).Select(n => $"m{n}").ToArray();
        foreach (var id in ids)
        {
            var from = id is "m1" or "m201" ? "desk@example.test" : "user@example.test";
            gmail.Messages[id] = GmailFake.Message(id, from, "Sample", "Please reply.");
        }
        foreach (var title in new[] { "First task", "Last task" })
        {
            openai.Outputs.Enqueue(
                $$"""{"decision":"task","reason":"Request.","title":"{{title}}","notes":"","date":null,"start_time":null,"end_time":null,"location":null}"""
            );
        }
        var pages = new List<string>();
        gmail.History = request =>
        {
            var query = QueryHelpers.ParseQuery(request.RequestUri!.Query);
            Assert.Equal("100", query["startHistoryId"].ToString());
            var page = query.GetValueOrDefault("pageToken").ToString();
            pages.Add(page);
            var offset = page switch
            {
                "" => 0,
                "second" => 100,
                "last" => 200,
                _ => throw new InvalidOperationException(),
            };
            return GmailFake.Reply(
                new
                {
                    history = ids.Skip(offset)
                        .Take(100)
                        .Select(id => new { messagesAdded = new[] { new { message = new { id } } } }),
                    nextPageToken = offset == 0 ? "second"
                    : offset == 100 ? "last"
                    : null,
                    historyId = "320",
                }
            );
        };

        await Pending();
        Assert.Equal(200, store.Read().Handled.Length);
        Assert.Single(planner.CreatedTasks);
        Assert.True(await service.Watch(default));
        Assert.True(await service.Receive(Push(320), Token(), default));
        Assert.True(await service.Receive(Push(320), Token(), default));
        Assert.Equal(["", "second", "last"], pages);
        Assert.Equal(ids, store.Read().Handled);
        Assert.Equal(["First task", "Last task"], planner.CreatedTasks.Select(task => task.Title));
        Assert.Equal(
            ["Last task", "First task"],
            (await service.Notifications(default)).Select(item => item.Title)
        );
        Assert.Equal(320UL, At(store));
        Assert.Null(store.Read().Resume);
    }

    [Fact]
    public async Task FivePagesResumeFromTheLastCompletedRecordEvenWithTriageDisabled()
    {
        await Configure(triage: false);
        var pages = 0;
        gmail.History = request =>
        {
            var query = QueryHelpers.ParseQuery(request.RequestUri!.Query);
            Assert.Contains("history(id,", query["fields"].ToString());
            Assert.Equal(pages == 5 ? "150" : "100", query["startHistoryId"].ToString());
            Assert.Equal(
                pages is 0 or 5 ? "" : $"page{pages}",
                query.GetValueOrDefault("pageToken").ToString()
            );
            pages++;
            return GmailFake.Reply(
                new
                {
                    history = new[]
                    {
                        new
                        {
                            id = (100 + pages * 10).ToString(),
                            messagesAdded = new[] { new { message = new { id = $"m{pages}" } } },
                        },
                    },
                    nextPageToken = pages < 6 ? $"page{pages}" : null,
                    historyId = "320",
                }
            );
        };
        await Pending();
        Assert.Equal(5, pages);
        Assert.True(await service.Receive(Push(320), Token(), default));
        Assert.Equal(6, pages);
        Assert.Empty(store.Read().Handled);
        Assert.Equal(320UL, At(store));
    }

    [Fact]
    public async Task AnOversizedRecordResumesAfterTheTimeAndMessageLimitsBeyondTheRecentIdCache()
    {
        await Configure();
        var ids = Enumerable.Range(1, 602).Select(n => $"m{n}").ToArray();
        foreach (var id in ids)
        {
            gmail.Messages[id] = GmailFake.Message(id, "user@example.test", "Sample", "Sample");
        }
        gmail.History = _ =>
            GmailFake.Reply(
                new
                {
                    history = new[]
                    {
                        new { id = "310", messagesAdded = ids.Select(id => new { message = new { id } }) },
                    },
                    historyId = "320",
                }
            );
        gmail.OnMessageRead = () => clock.Now = clock.Now.AddSeconds(31);
        await Pending();
        Assert.Equal(["m1"], store.Read().Handled);
        gmail.OnMessageRead = null;
        for (var batch = 0; batch < 3; batch++)
        {
            await Pending();
        }
        Assert.True(await service.Receive(Push(320), Token(), default));
        Assert.Equal(
            ids.Select(id => $"GET /messages/{id}"),
            gmail.Calls.Where(call => call.StartsWith("GET /messages/", StringComparison.Ordinal))
        );
        Assert.Equal(MailState.HandledLimit, store.Read().Handled.Length);
        Assert.Equal(320UL, At(store));
    }

    [Fact]
    public async Task ARejectedTokenAfterEmptyPagesRestartsAtTheSameCursorWithoutSkippingMail()
    {
        await Configure();
        var pages = 0;
        gmail.History = _ => GmailFake.Reply(new { nextPageToken = $"page{++pages}", historyId = "320" });
        await Pending();
        Assert.Equal("page5", Page(store));
        gmail.Messages["m1"] = GmailFake.Message("m1", "user@example.test", "Sample", "Sample");
        gmail.History = request =>
        {
            var query = QueryHelpers.ParseQuery(request.RequestUri!.Query);
            Assert.Equal("100", query["startHistoryId"].ToString());
            if (query.ContainsKey("pageToken"))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
            return GmailFake.Reply(
                new
                {
                    history = new[]
                    {
                        new { id = "310", messagesAdded = new[] { new { message = new { id = "m1" } } } },
                    },
                    historyId = "320",
                }
            );
        };
        Assert.True(await service.Receive(Push(320), Token(), default));
        Assert.Equal(["m1"], store.Read().Handled);
        Assert.Equal(320UL, At(store));
        Assert.DoesNotContain("GET /profile", gmail.Calls);
    }

    [Fact]
    public async Task ARejectedTokenAfterMailDoesNotSkipToLatestAndStoppingClearsProgress()
    {
        await Configure();
        store.Update(state => state with { Resume = new GoogleMail.HistoryPosition(100, "expired").Text() });
        gmail.History = _ => new HttpResponseMessage(HttpStatusCode.BadRequest);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Receive(Push(320), Token(), default)
        );
        Assert.Equal("mail_unavailable", error.Message);
        Assert.Equal(100UL, At(store));
        Assert.Equal("expired", Page(store));
        Assert.DoesNotContain("GET /profile", gmail.Calls);
        Assert.True(await service.StopWatch(default));
        Assert.Null(store.Read().Resume);
    }

    private async Task Pending()
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Receive(Push(320), Token(), default)
        );
        Assert.Equal(503, error.Status);
        Assert.Equal("mail_sync_pending", error.Message);
        Assert.Equal(100UL, At(store));
        Assert.NotNull(store.Read().Resume);
    }

    [Fact]
    public async Task FailuresAreCountedButNeverRetriedAndDisabledTriageReadsNothing()
    {
        await Configure();
        gmail.Messages["m1"] = GmailFake.Message("m1", "billing@example.test", "Invoice", "Pay soon.");
        History("m1");
        Assert.True(await service.Receive(Push(120), Token(), default));
        var status = await service.Status(default);
        Assert.Equal((1, 0, 0, 0, 1, "openai_quota"), Review(status));
        Assert.Equal(["m1"], store.Read().Handled);

        // An unexpected failure is counted against its message instead of ending the sync unrecorded.
        await service.StopWatch(default);
        await Configure();
        gmail.Messages["m3"] = GmailFake.Message("m3", "billing@example.test", "Invoice", "Pay soon.");
        openai.Failure = new HttpRequestException("synthetic failure");
        History("m3");
        Assert.True(await service.Receive(Push(120), Token(), default));
        status = await service.Status(default);
        Assert.Equal((1, 0, 0, 0, 1, "mail_triage_failed"), Review(status));
        Assert.Contains("m3", store.Read().Handled);
        openai.Failure = null;
        // Recent failures keep only the message ID, time and code, newest first.
        Assert.Equal(
            [("m3", "mail_triage_failed"), ("m1", "openai_quota")],
            status.Failures.Select(failure => (failure.MessageId, failure.Code))
        );
        Assert.All(status.Failures, failure => Assert.Equal(clock.Now, failure.FailedUtc));

        await service.StopWatch(default);
        await Configure(triage: false);
        History("m9");
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.DoesNotContain("GET /messages/m9", gmail.Calls);
        Assert.Equal(120UL, At(store));

        // What the host is missing is reported instead of calling OpenAI.
        openai.Current = openai.Current with
        {
            Mail = new(false, "openai_key_required", "sample-model", "low"),
        };
        await service.StopWatch(default);
        await Configure();
        History("m8");
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.Equal("openai_key_required", (await service.Status(default)).LastError);
        Assert.DoesNotContain("GET /messages/m8", gmail.Calls);
        Assert.Empty(await service.Notifications(default));
    }

    [Fact]
    public async Task AnExpiredCursorResumesFromNowAndAnExpiringWatchIsRenewed()
    {
        await Configure();
        gmail.History = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.Equal(900UL, At(store));
        Assert.Equal("history_expired", (await service.Status(default)).LastError);

        store.Update(state => state with { Position = new GoogleMail.HistoryPosition(100).Text() });
        History();
        clock.Now = clock.Now.AddDays(5);
        var renewals = gmail.Calls.Count(call => call == "POST /watch");
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.Equal(renewals + 1, gmail.Calls.Count(call => call == "POST /watch"));
        Assert.Equal(
            clock.Now.AddDays(7).ToUnixTimeMilliseconds(),
            store.Read().WatchExpiresUtc!.Value.ToUnixTimeMilliseconds()
        );
    }

    [Fact]
    public async Task WatchNeedsPushSettingsAndAConnectedMailbox()
    {
        foreach (var name in push.Values.Keys.ToArray())
        {
            var value = push.Values[name];
            push.Values.Remove(name);
            Assert.False((await service.Status(default)).PushConfigured);
            Assert.Equal(
                "mail_push_unconfigured",
                (await Assert.ThrowsAsync<ApiErrorException>(() => service.Watch(default))).Message
            );
            push.Values[name] = value;
        }
        credentials.Email = null;
        Assert.Equal(
            "mail_disconnected",
            (await Assert.ThrowsAsync<ApiErrorException>(() => service.Watch(default))).Message
        );
        var status = await service.Status(default);
        Assert.Equal((false, null, null), (status.Connected, status.Provider, status.Email));
        Assert.False(await service.StopWatch(default));
    }
}
