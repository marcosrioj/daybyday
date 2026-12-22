using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Extensions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Assistant.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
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
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private readonly RSA key = RSA.Create(2048);
    private readonly MailClock clock = new(new DateTimeOffset(2026, 12, 18, 20, 0, 0, TimeSpan.Zero));
    private readonly GmailFake gmail = new();
    private readonly OpenAiFake openai = new();
    private readonly PlannerFake planner = new();
    private readonly ActivityFake activity = new();
    private readonly MailCredentials credentials = new();
    private readonly ServiceProvider services;
    private readonly IMailService service;
    private readonly MailStore store;
    private int certificateFetches;

    public MailReceiveTests()
    {
        store = new MailStore(folder);
        services = new ServiceCollection()
            .AddMessageBusiness()
            .AddSingleton(store)
            .AddSingleton(new MailEndpoint(Host))
            .AddSingleton(new PushToken(new HttpClient(new Certificates(this)), clock))
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IHttpClientFactory>(gmail)
            .AddSingleton<IGoogleMailCredentials>(credentials)
            .AddSingleton<IOpenAiService>(openai)
            .AddSingleton<IGoogleTasksService>(planner)
            .AddSingleton<ICalendarService>(planner)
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
                    new { emailAddress = "owner@example.test", historyId = "900" }
                ),
                _ => new HttpResponseMessage(HttpStatusCode.InternalServerError),
            };
    }

    public void Dispose()
    {
        services.Dispose();
        key.Dispose();
        Directory.Delete(folder, true);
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
        string email = "owner@example.test",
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
                new MailSettingsRequestDto(
                    Topic,
                    Subscription,
                    Account,
                    triage,
                    "sample-list",
                    "America/Vancouver"
                ),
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

    // The owner and one member in one installation, each with their own Gmail grant.
    private (
        ServiceProvider Shared,
        IMailService Owner,
        IMailService Member,
        Guid Id,
        string Folder,
        IServiceScope Scope
    ) Installation()
    {
        var member = Guid.NewGuid();
        var memberFolder = Path.Combine(folder, "users", member.ToString("N"));
        var shared = new ServiceCollection()
            .AddMessageBusiness(folder)
            .AddScoped<ActingUser>()
            .AddScoped<ICurrentUser>(provider => new TestUser(
                provider.GetRequiredService<ActingUser>().Id ?? OwnerUser.OwnerId
            ))
            .AddScoped<IGoogleMailCredentials>(provider => new MailCredentials(
                UserRoles.IsOwner(provider.GetRequiredService<ICurrentUser>().UserId)
                    ? "owner@example.test"
                    : "member@example.test"
            ))
            .AddSingleton(new MailEndpoint(Host))
            .AddSingleton(new PushToken(new HttpClient(new Certificates(this)), clock))
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IHttpClientFactory>(gmail)
            .AddSingleton<IOpenAiService>(openai)
            .AddSingleton<IGoogleTasksService>(planner)
            .AddSingleton<ICalendarService>(planner)
            .AddSingleton<IActivityService>(activity)
            .AddSingleton(Work)
            .AddSingleton<IUserWork>(Work)
            .BuildServiceProvider();
        var owner = shared.CreateScope().ServiceProvider.GetRequiredService<IMailService>();
        var memberScope = shared.CreateScope();
        memberScope.ServiceProvider.GetRequiredService<ActingUser>().Id = member;
        return (
            shared,
            owner,
            memberScope.ServiceProvider.GetRequiredService<IMailService>(),
            member,
            memberFolder,
            memberScope
        );
    }

    [Fact]
    public async Task AMembersMailboxIsSyncedAsThatMemberAndNeverAsTheOwner()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var (shared, owner, mine, member, memberFolder, memberScope) = Installation();
        using var _ = shared;
        using var __ = memberScope;
        // The owner sets up the installation's push details. A member chooses only their own triage settings.
        Assert.True(
            await owner.Configure(
                new MailSettingsRequestDto(Topic, Subscription, Account, false, null, "America/Vancouver"),
                default
            )
        );
        Assert.True(
            await mine.Configure(
                new MailSettingsRequestDto(
                    "projects/x/topics/y",
                    null,
                    null,
                    true,
                    "member-list",
                    "America/Toronto"
                ),
                default
            )
        );
        Assert.True(await mine.Watch(default));
        var memberState = new MailStore(memberFolder).Read();
        Assert.Null(memberState.Topic);
        Assert.Equal(
            ("member@example.test", true, "member-list"),
            (memberState.WatchEmail, memberState.TriageEnabled, memberState.TaskListId)
        );
        var status = await mine.Status(default);
        Assert.True(status.PushConfigured);
        Assert.Equal(("member@example.test", true), (status.Email, status.Watching));
        Assert.Null(status.Topic);
        Assert.Null(status.Subscription);
        Assert.Null(status.ServiceAccount);
        // The push address names the owner's public hostname. The owner sees it and a member never does.
        Assert.Null(status.PushEndpoint);
        Assert.Equal($"https://{Host}/api/mail/push", (await owner.Status(default)).PushEndpoint);
        Assert.False((await owner.Status(default)).Watching);
        Assert.Null(new MailStore(folder).Read().WatchEmail);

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

        // A notification for a mailbox nobody watches is acknowledged without work.
        Assert.True(await owner.Receive(Push(120, "stranger@example.test"), Token(), default));
        Assert.DoesNotContain(gmail.Calls, call => call.Contains("/history", StringComparison.Ordinal));

        // The member's notification is processed as the member, with their cursor, settings and notifications.
        Assert.True(await owner.Receive(Push(120, "member@example.test"), Token(), default));
        Assert.Single(planner.CreatedTasks);
        Assert.Single(openai.Prompts);
        Assert.Equal(120UL, new MailStore(memberFolder).Read().HistoryId);
        Assert.Equal(["m1"], new MailStore(memberFolder).Read().Handled);
        Assert.Equal("Pay the sample invoice", Assert.Single(await mine.Notifications(default)).Title);
        Assert.Empty(await owner.Notifications(default));
        Assert.Null(new MailStore(folder).Read().HistoryId);
        Assert.Equal("member-list", planner.CreatedTasks[0].ListId);
    }

    private BackupGate Work { get; } = new(TimeSpan.FromSeconds(10));

    // A mailbox window is work of its user. A restore of that user waits for the window and refuses a notice that
    // arrives meanwhile, so Pub/Sub delivers it again later. Another user's mailbox is not held back.
    [Fact]
    public async Task ARestoreOfOneUserWaitsForTheirMailboxWindowAndHoldsBackOnlyTheirNotices()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var (shared, owner, mine, member, _, memberScope) = Installation();
        using var _ = shared;
        using var __ = memberScope;
        Assert.True(
            await owner.Configure(
                new MailSettingsRequestDto(Topic, Subscription, Account, false, null, "America/Vancouver"),
                default
            )
        );
        Assert.True(
            await mine.Configure(
                new MailSettingsRequestDto("projects/x/topics/y", null, null, false, null, "America/Toronto"),
                default
            )
        );
        Assert.True(await owner.Watch(default));
        Assert.True(await mine.Watch(default));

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

        // The member's window is open when the member's restore begins, so the restore waits for it.
        var window = Task.Run(() => owner.Receive(Push(120, "member@example.test"), Token(), default));
        Assert.True(await entered.WaitAsync(TimeSpan.FromSeconds(10)));
        var restore = Work.BeginRestore(member, default);
        await Task.Delay(200);
        Assert.False(restore.IsCompleted);

        // The owner's notice is served and the member's own is refused with a retryable answer.
        Assert.True(await owner.Receive(Push(120), Token(), default).WaitAsync(TimeSpan.FromSeconds(10)));
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            owner.Receive(Push(130, "member@example.test"), Token(), default)
        );
        Assert.Equal(("backup_busy", 503), (refused.Message, refused.Status));

        release.Set();
        // The window was told to stop when the restore began, so it ends with a retryable answer, not a half-done sync.
        var stopped = await Assert.ThrowsAsync<ApiErrorException>(() =>
            window.WaitAsync(TimeSpan.FromSeconds(10))
        );
        Assert.Equal(("backup_busy", 503), (stopped.Message, stopped.Status));
        using var held = await restore.WaitAsync(TimeSpan.FromSeconds(10));
        var during = await Assert.ThrowsAsync<ApiErrorException>(() =>
            owner.Receive(Push(130, "member@example.test"), Token(), default)
        );
        Assert.Equal("backup_busy", during.Message);
        Assert.True(await owner.Receive(Push(130), Token(), default));
        held.Dispose();
        Assert.True(await owner.Receive(Push(130, "member@example.test"), Token(), default));
    }

    [Fact]
    public async Task OneMailboxNeverOverlapsItselfButTwoMailboxesSyncAtTheSameTime()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var (shared, owner, mine, _, _, memberScope) = Installation();
        using var _ = shared;
        using var __ = memberScope;
        Assert.True(
            await owner.Configure(
                new MailSettingsRequestDto(Topic, Subscription, Account, false, null, "America/Vancouver"),
                default
            )
        );
        Assert.True(
            await mine.Configure(
                new MailSettingsRequestDto("projects/x/topics/y", null, null, false, null, "America/Toronto"),
                default
            )
        );
        Assert.True(await owner.Watch(default));
        Assert.True(await mine.Watch(default));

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

        var slow = Task.Run(() => owner.Receive(Push(120, "member@example.test"), Token(), default));
        Assert.True(await entered.WaitAsync(TimeSpan.FromSeconds(10)));

        // The owner's mailbox is not held back by the member's.
        Assert.True(await owner.Receive(Push(120), Token(), default).WaitAsync(TimeSpan.FromSeconds(10)));
        // The member's own mailbox is busy, so Pub/Sub is asked to deliver the notice again.
        var busy = await Assert.ThrowsAsync<ApiErrorException>(() =>
            owner.Receive(Push(130, "member@example.test"), Token(), default)
        );
        Assert.Equal(("mail_sync_busy", 503), (busy.Message, busy.Status));

        release.Set();
        Assert.True(await slow.WaitAsync(TimeSpan.FromSeconds(10)));
        // Once the window ends the same mailbox is served again.
        Assert.True(await owner.Receive(Push(130, "member@example.test"), Token(), default));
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
        // A message from the owner's own address is skipped before OpenAI, like a test sent to oneself.
        gmail.Messages["m3"] = GmailFake.Message(
            "m3",
            "Owner <owner@example.test>",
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
        Assert.Contains(
            "after OpenAI triage with sample-model (low) through the ChatGPT plan.",
            Assert.Single(activity.Entries).Detail
        );
        var status = await service.Status(default);
        Assert.True(status.Watching);
        Assert.True(status.PushConfigured);
        Assert.Equal(Audience, status.PushEndpoint);
        // Each reviewed message is skipped, ignored, created from or failed.
        Assert.Equal((3, 1, 1, 1, 0, (string?)null), Review(status));
        Assert.Equal(120UL, store.Read().HistoryId);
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
        Assert.Equal(130UL, store.Read().HistoryId);
        var receipt = Assert.Single(await service.Notifications(default));
        Assert.Equal(("task", "sample-list", "task-1"), (receipt.Kind, receipt.ListId, receipt.RecordId));
        Assert.Equal("Pay the sample invoice", receipt.Title);
        Assert.Equal(reviewed, receipt.CreatedUtc);
        Assert.False(receipt.Read);
        Assert.DoesNotContain(
            "Pay the sample invoice",
            await File.ReadAllTextAsync(Path.Combine(folder, "gmail.json"))
        );
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(Path.Combine(folder, "gmail.json"))
            );
        }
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
        Assert.Equal(("event", MailTriage.EventId("visit")), (visit.Kind, visit.RecordId));
        Assert.Null(visit.ListId);
        Assert.NotEqual(Guid.Empty, visit.Id);
        Assert.NotEqual(receipts[0].Id, visit.Id);
        Assert.All(receipts, item => Assert.False(item.Read));
        var calls = gmail.Calls.Count;
        var read = new MailNotificationsReadRequestDto([visit.Id, visit.Id, Guid.NewGuid()]);
        Assert.True(await service.MarkNotificationsRead(read, default));
        Assert.True(await service.MarkNotificationsRead(read, default));
        var updated = new MailStore(folder).Notifications();
        Assert.Equal([receipts[0], visit with { Read = true }], updated);
        Assert.Equal(calls, gmail.Calls.Count);
        Assert.Equal(2, openai.Prompts.Count);
        Assert.Equal(2, activity.Entries.Count);
        var path = Path.Combine(folder, "notifications.json");
        var stored = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("desk@example.test", stored);
        Assert.DoesNotContain("Private notes", stored);
        Assert.DoesNotContain("Appointment", stored);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
    }

    [Theory]
    [InlineData(409)]
    [InlineData(503)]
    public async Task ExistingOrFailedCalendarEventsNeverGenerateANewCreationNotification(int status)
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
        Assert.Equal(status == 409 ? "succeeded" : "failed", Assert.Single(activity.Entries).Status);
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
        Assert.Empty(Directory.GetFiles(folder));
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
        store.Notify(first);
        for (var i = 2; i <= 100; i++)
        {
            store.Notify(first with { Id = Guid.NewGuid(), RecordId = $"task-{i}" });
        }
        var opened = await service.Notifications(default);
        Assert.Equal(100, opened.Length);
        var arrival = first with { Id = Guid.NewGuid(), RecordId = "task-101" };
        store.Notify(arrival);
        Assert.True(
            await service.MarkNotificationsRead(new(opened.Select(item => item.Id).ToArray()), default)
        );
        // A duplicate target or activity must never change what is unread.
        store.Notify(opened[0] with { Id = Guid.NewGuid() });
        store.Notify(arrival with { RecordId = "another-task" });
        var current = await service.Notifications(default);
        Assert.Equal(100, current.Length);
        Assert.Equal(arrival, current[0]);
        Assert.All(current.Skip(1), item => Assert.True(item.Read));
        Assert.DoesNotContain(current, item => item.Id == first.Id);
    }

    [Fact]
    public async Task InvalidOrUnprotectedNotificationFilesAreNeverExposed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var path = Path.Combine(folder, "notifications.json");
        var item = new MailNotificationDto(
            Guid.NewGuid(),
            "task",
            "Sample",
            "task-1",
            "list",
            clock.Now,
            false
        );
        await File.WriteAllTextAsync(path, "[]");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
        await Assert.ThrowsAsync<ApiErrorException>(() => service.Notifications(default));

        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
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
            await File.WriteAllTextAsync(path, json);
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => service.Notifications(default));
            Assert.Equal((503, "mail_unavailable"), (error.Status, error.Message));
        }
    }

    [Fact]
    public async Task UnavailableNotificationStorageCannotTurnAConfirmedCreationIntoARetry()
    {
        await Configure();
        var path = Path.Combine(folder, "notifications.json");
        await File.WriteAllTextAsync(path, "damaged");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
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
        Assert.Equal("damaged", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task RedeliveryReachesMessage201AndNeverRepeatsAWrite()
    {
        await Configure();
        var ids = Enumerable.Range(1, 201).Select(n => $"m{n}").ToArray();
        foreach (var id in ids)
        {
            var from = id is "m1" or "m201" ? "desk@example.test" : "owner@example.test";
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
        Assert.Equal(320UL, store.Read().HistoryId);
        Assert.Null(store.Read().Progress);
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
        Assert.Equal(320UL, store.Read().HistoryId);
    }

    [Fact]
    public async Task AnOversizedRecordResumesAfterTheTimeAndMessageLimitsBeyondTheRecentIdCache()
    {
        await Configure();
        var ids = Enumerable.Range(1, 602).Select(n => $"m{n}").ToArray();
        foreach (var id in ids)
        {
            gmail.Messages[id] = GmailFake.Message(id, "owner@example.test", "Sample", "Sample");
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
        Assert.Equal(320UL, store.Read().HistoryId);
    }

    [Fact]
    public async Task ARejectedTokenAfterEmptyPagesRestartsAtTheSameCursorWithoutSkippingMail()
    {
        await Configure();
        var pages = 0;
        gmail.History = _ => GmailFake.Reply(new { nextPageToken = $"page{++pages}", historyId = "320" });
        await Pending();
        Assert.Equal("page5", store.Read().Progress?.PageToken);
        gmail.Messages["m1"] = GmailFake.Message("m1", "owner@example.test", "Sample", "Sample");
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
        Assert.Equal(320UL, store.Read().HistoryId);
        Assert.DoesNotContain("GET /profile", gmail.Calls);
    }

    [Fact]
    public async Task ARejectedTokenAfterMailDoesNotSkipToLatestAndStoppingClearsProgress()
    {
        await Configure();
        store.Update(state => state with { Progress = new MailProgress(100, "expired") });
        gmail.History = _ => new HttpResponseMessage(HttpStatusCode.BadRequest);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Receive(Push(320), Token(), default)
        );
        Assert.Equal("gmail_unavailable", error.Message);
        Assert.Equal(100UL, store.Read().HistoryId);
        Assert.Equal("expired", store.Read().Progress?.PageToken);
        Assert.DoesNotContain("GET /profile", gmail.Calls);
        Assert.True(await service.StopWatch(default));
        Assert.Null(store.Read().Progress);
    }

    private async Task Pending()
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Receive(Push(320), Token(), default)
        );
        Assert.Equal(503, error.Status);
        Assert.Equal("mail_sync_pending", error.Message);
        Assert.Equal(100UL, store.Read().HistoryId);
        Assert.NotNull(store.Read().Progress);
    }

    [Fact]
    public async Task FailuresAreCountedButNeverRetriedAndDisabledTriageReadsNothing()
    {
        await Configure();
        gmail.Messages["m1"] = GmailFake.Message("m1", "billing@example.test", "Invoice", "Pay soon.");
        History("m1");
        Assert.True(await service.Receive(Push(120), Token(), default));
        var status = await service.Status(default);
        Assert.Equal((1, 0, 0, 0, 1, "chatgpt_quota"), Review(status));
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
            [("m3", "mail_triage_failed"), ("m1", "chatgpt_quota")],
            status.Failures.Select(failure => (failure.MessageId, failure.Code))
        );
        Assert.All(status.Failures, failure => Assert.Equal(clock.Now, failure.FailedUtc));

        await service.StopWatch(default);
        await Configure(triage: false);
        History("m9");
        Assert.True(await service.Receive(Push(120), Token(), default));
        Assert.DoesNotContain("GET /messages/m9", gmail.Calls);
        Assert.Equal(120UL, store.Read().HistoryId);

        // The selected connection's problem is reported instead of calling OpenAI.
        openai.Current = openai.Current with
        {
            Provider = OpenAiProviders.Platform,
            Ready = false,
            Problem = "openai_key_required",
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
        Assert.Equal(900UL, store.Read().HistoryId);
        Assert.Equal("history_expired", (await service.Status(default)).LastError);

        store.Update(state => state with { HistoryId = 100 });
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
    public async Task WatchNeedsPushSettingsAndGmailConsent()
    {
        Assert.Equal(
            "mail_push_unconfigured",
            (await Assert.ThrowsAsync<ApiErrorException>(() => service.Watch(default))).Message
        );
        Assert.True(
            await service.Configure(
                new MailSettingsRequestDto(Topic, Subscription, Account, false, null, "UTC"),
                default
            )
        );
        credentials.Email = null;
        Assert.Equal(
            "gmail_disconnected",
            (await Assert.ThrowsAsync<ApiErrorException>(() => service.Watch(default))).Message
        );
        Assert.False((await service.Status(default)).Connected);
        Assert.False(await service.StopWatch(default));
    }
}
