using System.Net;
using System.Text.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Assistant.Business.OpenAi.Configuration;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Messages.Business.Conversation.Gmail;
using DayByDay.Messages.Common.Persistence.Keys;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Messages through the whole host, the way a page and an assistant reach them: the routes, the tools, the permissions and
// the handlers are the real ones. A mailbox at the fake Gmail, one at Postbox that can do less, and a number of the simulator
// stand behind them.
[Collection("planning")]
public sealed partial class MessageHostTests(PlanningDatabase database)
{
    private const string Machine = FakeTwilio.Hostname;
    private const string Public = "daybyday.example.test";
    private const string Sam = "Sam Guest <sam@example.test>";
    private const string Upload = "POST /upload/messages/send";
    private const string Why = "The user asked for it.";

    // One person with what they connected.
    private sealed class World(
        BrowserHost host,
        BrowserHost.Browser user,
        Guid id,
        TestClock clock,
        FakeGmail gmail,
        PostboxServer postbox,
        FakeConnections connections
    ) : IAsyncDisposable
    {
        public BrowserHost Host => host;
        public BrowserHost.Browser User => user;
        public Guid Id => id;
        public TestClock Clock => clock;
        public FakeGmail Gmail => gmail;
        public PostboxServer Postbox => postbox;
        public FakeConnections Connections => connections;

        public ValueTask DisposeAsync() => host.DisposeAsync();

        public Task<JsonElement> Page(string method, string path, object? body = null, int expected = 200) =>
            host.Json(user, method, path, body, expected);

        public Task<HostAssistant> Assistant(params string[] scopes) =>
            HostAssistant.Connect(host, Machine, id, scopes);

        public Task Run() => Page("POST", "/api/messages/run");

        public async Task Pass(TimeSpan time)
        {
            clock.Advance(time);
            await Run();
        }

        // Connects a mailbox and lets DayByDay save its new mail.
        public async Task<(FakeMailbox Mailbox, Guid Account)> Mailbox(string provider, string address)
        {
            var mailbox =
                provider == GmailProvider.ProviderId ? gmail.Mailbox(address) : postbox.Mailbox(address);
            connections.Connect(id, provider, address, true, mailbox.Token);
            var account = MailboxIds.Of(id, provider, address);
            await Page(
                "PUT",
                $"/api/messages/mailboxes/{account}/keep",
                new { keep = true, noticeVersion = MessageNotices.Keeping }
            );
            await Run();
            return (mailbox, account);
        }

        public Task<(FakeMailbox Mailbox, Guid Account)> Mailbox() =>
            Mailbox(GmailProvider.ProviderId, "ana@example.test");

        public Task<(FakeMailbox Mailbox, Guid Account)> OtherMailbox() =>
            Mailbox(Messages.Postbox.ProviderId, "ana" + Messages.Postbox.Domain);

        // The time when the worker looks into a mailbox again.
        public Task Look() => Pass(TimeSpan.FromMinutes(6));

        // The conversations as the page lists them.
        public async Task<JsonElement[]> Threads(string query = "") =>
            [.. (await Page("GET", "/api/messages/threads" + query)).GetProperty("items").EnumerateArray()];

        public async Task<JsonElement[]> In(JsonElement thread) =>
            [
                .. (await Page("GET", $"/api/messages/threads/{thread.GetProperty("id").GetString()}"))
                    .GetProperty("messages")
                    .EnumerateArray(),
            ];
    }

    private async Task<World> Start(string mode = SmsModes.Disabled, HttpClient? responses = null)
    {
        var clock = new TestClock(DateTimeOffset.UtcNow);
        var gmail = new FakeGmail { Now = () => clock.Now };
        var postbox = new PostboxServer(() => clock.Now);
        var connections = new FakeConnections();
        var host = await BrowserHost.Start(database, new McpIngress(Machine, Public), services =>
        {
            Postbox.Add(services);
            if (responses == null)
            {
                services.AddSingleton<IOpenAiService>(new OpenAiFake());
            }
            else
            {
                services
                    .AddSingleton(new OpenAiOptions("synthetic", "sample-model", "low"))
                    .AddSingleton(new OpenAiResponses(responses));
            }
            services
                .AddSingleton<TimeProvider>(clock)
                .AddSingleton<IVariables>(new MessageTestSettings { [Variables.SmsMode] = mode })
                .AddSingleton(postbox)
                .AddScoped(provider => connections.Of(provider.GetRequiredService<ICurrentUser>()))
                .AddSingleton(
                    new OAuthOptions { Issuer = $"https://{Machine}", AuthorizeBase = $"https://{Public}" }
                )
                .Configure<HttpClientFactoryOptions>(nameof(GmailProvider), options =>
                    options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = gmail)
                );
        });
        var user = await host.SignIn("ana");
        await using var security = PlanningDatabase.SecurityContext(host.Rows);
        var id = await security.Users.Select(row => row.Id).SingleAsync();
        return new(host, user, id, clock, gmail, postbox, connections);
    }

    private static string? Text(JsonElement item, string name) => item.GetProperty(name).GetString();

    // ---- what an assistant does, from the first look to the last ----

    // No phone and no number is there. The assistant finds the account, shows the email with its file, sends it once the user
    // agreed and sees what became of it. Another text needs another agreement.
    [PlanningFact]
    public async Task AnAssistantSendsAnEmailWithAFileThatTheUserSawFirst()
    {
        await using var world = await Start();
        var (mailbox, account) = await world.Mailbox();
        var assistant = await world.Assistant(McpScopes.EmailRead, McpScopes.EmailSend);

        var status = await assistant.Call("messages_status", new { });
        Assert.Equal(
            ["email"],
            status.GetProperty("channels").EnumerateArray().Select(item => item.GetString())
        );
        var shown = Assert.Single(status.GetProperty("accounts").EnumerateArray());
        Assert.Equal(account.ToString(), Text(shown.GetProperty("account"), "id"));
        Assert.Contains("send", shown.GetProperty("can").EnumerateArray().Select(item => item.GetString()));

        object Email(string body) =>
            new
            {
                to = new[] { "sam@example.test" },
                subject = "The visit",
                body,
                attachments = new[] { new { fileName = "visit.txt", text = "Gate 4" } },
                accountId = account,
            };
        var seen = await assistant.Call(
            "messages_send",
            new
            {
                email = Email("See the file."),
                preview = true,
                detail = Why,
                idempotencyKey = "see",
            }
        );
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("messageId").ValueKind);
        var preview = seen.GetProperty("message").GetProperty("email");
        Assert.Equal("ana@example.test", Text(preview, "from"));
        Assert.Equal(
            "visit.txt",
            Text(Assert.Single(preview.GetProperty("files").EnumerateArray()), "fileName")
        );
        Assert.Empty(mailbox.Sent);
        var approval = Text(preview, "approval");

        await assistant.Refused(
            "APPROVAL_REQUIRED",
            "messages_send",
            new
            {
                email = Email("See the other file."),
                approval,
                detail = Why,
                idempotencyKey = "other",
            }
        );
        Assert.Empty(mailbox.Sent);

        var send = new
        {
            email = Email("See the file."),
            approval,
            detail = Why,
            idempotencyKey = "send",
        };
        var sent = await assistant.Call("messages_send", send);
        Assert.Equal(MessageStates.Accepted, Text(sent, "state"));
        // The assistant did not hear the answer and asks again, with the same key and with a new one.
        Assert.Equal(Text(sent, "messageId"), Text(await assistant.Call("messages_send", send), "messageId"));
        Assert.Equal(
            Text(sent, "messageId"),
            Text(await assistant.Call("messages_send", send with { idempotencyKey = "again" }), "messageId")
        );
        var mail = Assert.Single(mailbox.Sent);
        Assert.Equal(("See the file.", "visit.txt"), (mail.Text.Trim(), Assert.Single(mail.Files).Name));

        await world.Look();
        var message = (
            await assistant.Call("messages_get", new { messageId = Text(sent, "messageId") })
        ).GetProperty("message");
        Assert.Equal(
            (MessageStates.Sent, "mcp", "Muse"),
            (Text(message, "state"), Text(message, "source"), Text(message, "agent"))
        );
        // The page shows the same message and who sent it.
        var page = await world.Page("GET", $"/api/messages/{Text(sent, "messageId")}");
        Assert.Equal("Muse", Text(page, "agent"));
        Assert.Single(mailbox.Sent);
    }

    // Somebody writes by email and somebody else by text. Each answer goes back on the channel and from the account to which
    // the message came, and a text message waits for the agreement of the user.
    [PlanningFact]
    public async Task AnAnswerStaysOnTheChannelOfItsMessage()
    {
        await using var world = await Start(SmsModes.Simulation);
        await HostPhone.Connect(world.Host, world.User, world.Id);
        var (gmail, _) = await world.Mailbox();
        var (postbox, _) = await world.OtherMailbox();
        var mail = gmail.Receives(Sam, "Parking", "Where can I park?");
        await world.Page(
            "POST",
            "/api/messages/sms/simulation/inbound",
            new { text = "Where can I park?", number = "+1 514 555 0120" }
        );
        await world.Look();

        var assistant = await world.Assistant(
            McpScopes.EmailRead,
            McpScopes.EmailSend,
            McpScopes.SmsRead,
            McpScopes.SmsSend
        );
        var threads = (await assistant.Call("messages_threads", new { }))
            .GetProperty("items")
            .EnumerateArray()
            .ToDictionary(item => Text(item, "channel")!, item => Text(item, "id"));
        Assert.Equal(["email", "sms"], threads.Keys.Order());
        // An assistant that looks does not mark anything as read for the user.
        await assistant.Call("messages_thread_get", new { threadId = threads["email"] });
        Assert.All(await world.Threads(), item => Assert.Equal(1, item.GetProperty("unread").GetInt32()));

        object Answer(string channel, string key, string? approval = null) =>
            new
            {
                threadId = threads[channel],
                reply = new { text = "Behind the house.", approval },
                detail = Why,
                idempotencyKey = key,
            };
        Assert.Equal(
            MessageStates.Accepted,
            Text(await assistant.Call("messages_reply", Answer("email", "mail")), "state")
        );
        var answer = Assert.Single(gmail.Sent);
        Assert.Equal((mail.ThreadId, "Re: Parking"), (answer.ThreadId, answer.Subject));
        Assert.Equal(mail.Header("Message-ID"), answer.Header("In-Reply-To"));

        var waits = await assistant.Refused("APPROVAL_REQUIRED", "messages_reply", Answer("sms", "text"));
        Assert.Contains("Behind the house.", Text(waits, "text"));
        // The refused call did nothing, so its key serves the one that the user agreed to.
        var sent = await assistant.Call("messages_reply", Answer("sms", "text", Text(waits, "approval")));
        Assert.Equal(MessageStates.Pending, Text(sent, "state"));
        await world.Run();
        var text = (
            await assistant.Call("messages_get", new { messageId = Text(sent, "messageId") })
        ).GetProperty("message");
        Assert.Equal(("sms", MessageStates.Accepted), (Text(text, "channel"), Text(text, "state")));
        Assert.Single(gmail.Sent);
        Assert.Empty(postbox.Sent);
    }

    // The mailbox took the email and its answer was lost. The assistant hears that nobody knows, gets the same answer when it
    // repeats the call, reads how far the message is, and never has a reason to send it again.
    [PlanningFact]
    public async Task AfterAnAnswerThatWasLostTheAssistantReadsTheStateAndNothingGoesOutTwice()
    {
        await using var world = await Start();
        var (mailbox, _) = await world.Mailbox();
        var assistant = await world.Assistant(McpScopes.EmailRead, McpScopes.EmailSend);
        var send = new
        {
            email = new
            {
                to = new[] { "sam@example.test" },
                subject = "The visit",
                body = "At noon.",
            },
            detail = Why,
            idempotencyKey = "lost",
        };
        world.Gmail.Lose(Upload);
        var lost = await assistant.Refused("PROVIDER_ERROR", "messages_send", send);
        Assert.Equal(("unconfirmed", MessageStates.Unknown), (Text(lost, "reason"), Text(lost, "state")));
        await assistant.Refused("IDEMPOTENCY_KEY_IN_PROGRESS", "messages_send", send);
        async Task<string?> State() =>
            Text(
                (
                    await assistant.Call("messages_get", new { messageId = Text(lost, "messageId") })
                ).GetProperty("message"),
                "state"
            );
        Assert.Equal(MessageStates.Unknown, await State());

        await world.Pass(TimeSpan.FromMinutes(2));
        Assert.Equal(MessageStates.Sent, await State());
        Assert.Single(mailbox.Sent);
        Assert.Equal(1, world.Gmail.Count(Upload));
    }

    // ---- what is refused ----

    // Nothing is guessed when a call names two things, one that belongs elsewhere, or none. No provider hears of it.
    [PlanningFact]
    public async Task ACombinationThatMakesNoSenseIsRefusedBeforeAnythingHappens()
    {
        await using var world = await Start(SmsModes.Simulation);
        await HostPhone.Connect(world.Host, world.User, world.Id);
        var (gmail, account) = await world.Mailbox();
        var (postbox, other) = await world.OtherMailbox();
        var mail = gmail.Receives(Sam, "Parking", "Where can I park?");
        await world.Page(
            "POST",
            "/api/messages/sms/simulation/inbound",
            new { text = "Where can I park?", number = "+1 514 555 0120" }
        );
        await world.Look();
        var threads = await world.Threads();
        var email = (await world.In(threads.Single(item => Text(item, "channel") == "email")))[0];
        var text = (await world.In(threads.Single(item => Text(item, "channel") == "sms")))[0];
        var assistant = await world.Assistant(
            McpScopes.EmailRead,
            McpScopes.EmailWrite,
            McpScopes.EmailSend,
            McpScopes.SmsRead,
            McpScopes.SmsWrite,
            McpScopes.SmsSend
        );
        world.Gmail.Forget();
        var before = world.Postbox.Calls.Length;

        var letter = new
        {
            to = new[] { "sam@example.test" },
            subject = "The visit",
            body = "At noon.",
            accountId = account,
        };
        var words = new
        {
            itemKind = "event",
            itemId = "event1",
            text = "At noon.",
        };
        async Task Refused(string tool, object arguments, string field)
        {
            var details = await assistant.Refused("VALIDATION_ERROR", tool, arguments);
            Assert.Equal(field, Text(details, "field"));
        }
        // An email together with a draft, or with the account beside it instead of inside.
        await Refused(
            "messages_send",
            new
            {
                email = letter,
                draftId = Guid.NewGuid(),
                detail = Why,
                idempotencyKey = "1",
            },
            "email"
        );
        await Refused(
            "messages_send",
            new
            {
                email = letter,
                accountId = other,
                detail = Why,
                idempotencyKey = "2",
            },
            "accountId"
        );
        await Refused("messages_send", new { detail = Why, idempotencyKey = "3" }, "draft");
        // Both channels in one draft, or none.
        await Refused(
            "messages_draft_create",
            new
            {
                email = letter,
                sms = words,
                detail = Why,
                idempotencyKey = "4",
            },
            "sms"
        );
        await Refused("messages_draft_create", new { detail = Why, idempotencyKey = "5" }, "email");
        // A field that does not exist, and an account for what DayByDay saved itself.
        await Refused(
            "messages_get",
            new { messageId = Text(email, "id"), number = "+1 514 555 0120" },
            "number"
        );
        await Refused(
            "messages_get",
            new { messageId = Text(email, "id"), accountId = account },
            "accountId"
        );
        // Two mailboxes could send it, and only the user knows which one is meant.
        var choice = await assistant.Refused(
            "VALIDATION_ERROR",
            "messages_send",
            new
            {
                email = new
                {
                    letter.to,
                    letter.subject,
                    letter.body,
                },
                detail = Why,
                idempotencyKey = "6",
            }
        );
        Assert.Equal(
            new[] { account.ToString(), other.ToString() }.Order(),
            choice.GetProperty("choices").EnumerateArray().Select(item => Text(item, "id")).Order()
        );
        // A text message has no files, no recipients besides its own and nothing to forward.
        var forward = await assistant.Refused(
            "UNSUPPORTED",
            "messages_forward",
            new
            {
                messageId = Text(text, "id"),
                forward = new { to = new[] { "sam@example.test" } },
                detail = Why,
                idempotencyKey = "7",
            }
        );
        Assert.Equal(
            ("messageId", "Only an email can be forwarded."),
            (Text(forward, "field"), Text(forward, "reason"))
        );
        await Refused("messages_get", new { }, "messageId");
        await Refused(
            "messages_thread_get",
            new { threadId = Text(threads[0], "id"), remoteThreadId = "t1" },
            "threadId"
        );
        await Refused("messages_draft_get", new { }, "draftId");
        await Refused(
            "messages_reply",
            new
            {
                messageId = Text(text, "id"),
                reply = new { text = "Here.", email = new { replyAll = true } },
                detail = Why,
                idempotencyKey = "8",
            },
            "email"
        );
        Assert.Empty(gmail.Sent);
        Assert.Empty(postbox.Sent);
        Assert.Empty(world.Gmail.Calls);
        Assert.Equal(before, world.Postbox.Calls.Length);
        Assert.Contains("UNREAD", mail.Labels);
    }

    // Postbox keeps no drafts, has no labels and moves nothing. The page, the routes and the tools all say so, with the same
    // reason, and the abilities that it has work.
    [PlanningFact]
    public async Task WhatAServiceCannotDoIsRefusedTheSameWayEverywhere()
    {
        await using var world = await Start();
        var (postbox, _) = await world.OtherMailbox();
        var mail = postbox.Receives(Sam, "Parking", "Where can I park?");
        await world.Look();
        var thread = Assert.Single(await world.Threads());
        var message = Assert.Single(await world.In(thread));
        var shown = Assert.Single(
            (await world.Page("GET", "/api/messages")).GetProperty("accounts").EnumerateArray()
        );
        var blocked = shown
            .GetProperty("blocked")
            .EnumerateArray()
            .ToDictionary(item => Text(item, "name")!, item => Text(item, "reason"));
        Assert.Equal(
            ("unsupported", "unsupported", "unsupported"),
            (blocked["labels"], blocked["organize"], blocked["trash"])
        );

        var refused = await world.Page(
            "PATCH",
            $"/api/messages/{Text(message, "id")}/mailbox",
            new { archived = true },
            409
        );
        Assert.Equal("message_unsupported", Text(refused, "errorCode"));

        var assistant = await world.Assistant(McpScopes.EmailRead, McpScopes.EmailWrite, McpScopes.EmailSend);
        foreach (
            var (tool, arguments) in new (string, object)[]
            {
                (
                    "messages_modify",
                    new { change = new { remoteIds = new[] { mail.Id }, archived = true }, detail = Why }
                ),
                ("messages_trash", new { trash = new { trashed = true, remoteId = mail.Id }, detail = Why }),
                ("messages_labels_list", new { }),
                ("messages_label_create", new { label = new { name = "Visits" }, detail = Why }),
                ("messages_drafts_list", new { mailbox = true }),
            }
        )
        {
            var details = await assistant.Refused("UNSUPPORTED", tool, arguments);
            Assert.Equal("accountId", Text(details, "field"));
            Assert.Contains("postbox", Text(details, "reason"), StringComparison.OrdinalIgnoreCase);
        }

        // It can answer, also from a draft, which stays in DayByDay until it is sent.
        var draft = await assistant.Call(
            "messages_draft_create",
            new
            {
                email = new { body = "Behind the house.", replyToId = Text(message, "id") },
                detail = Why,
                idempotencyKey = "draft",
            }
        );
        var approval = Text(draft.GetProperty("preview").GetProperty("email"), "approval");
        var sent = await assistant.Call(
            "messages_send",
            new
            {
                draftId = Text(draft, "id"),
                approval,
                detail = Why,
                idempotencyKey = "send",
            }
        );
        Assert.Equal(MessageStates.Accepted, Text(sent, "state"));
        Assert.Equal(
            (mail.ThreadId, "Behind the house."),
            (Assert.Single(postbox.Sent).ThreadId, postbox.Sent[0].Text.Split('\n')[0].Trim())
        );
    }

    // ---- who may do what ----

    // Reading, organizing and sending are three permissions on each channel. One tool for both channels never opens the other
    // one, and an assistant that only sends learns nothing about what is there.
    [PlanningFact]
    public async Task EachPermissionOpensItsOwnChannelAndItsOwnKindOfAction()
    {
        await using var world = await Start(SmsModes.Simulation);
        await HostPhone.Connect(world.Host, world.User, world.Id);
        var (gmail, _) = await world.Mailbox();
        gmail.Receives(Sam, "Parking", "Where can I park?");
        await world.Page(
            "POST",
            "/api/messages/sms/simulation/inbound",
            new { text = "Is the zebra crossing open?", number = "+1 514 555 0120" }
        );
        await world.Look();
        var threads = await world.Threads();
        var email = threads.Single(item => Text(item, "channel") == "email");
        var sms = threads.Single(item => Text(item, "channel") == "sms");

        // An assistant for email cannot see text messages through a tool that both share.
        var reader = await world.Assistant(McpScopes.EmailRead);
        var listed = await reader.Call("messages_threads", new { });
        Assert.Equal(1, listed.GetProperty("total").GetInt32());
        Assert.Equal("email", Text(Assert.Single(listed.GetProperty("items").EnumerateArray()), "channel"));
        Assert.Equal(
            0,
            (await reader.Call("messages_search", new { query = "zebra" }))
                .GetProperty("history")
                .GetProperty("total")
                .GetInt32()
        );
        var status = await reader.Call("messages_status", new { });
        Assert.Equal(1, status.GetProperty("unread").GetInt32());
        Assert.Equal(JsonValueKind.Null, status.GetProperty("sms").ValueKind);
        Assert.Single(status.GetProperty("accounts").EnumerateArray());
        foreach (
            var (tool, arguments) in new (string, object)[]
            {
                ("messages_thread_get", new { threadId = Text(sms, "id") }),
                ("messages_get", new { messageId = Text((await world.In(sms))[0], "id") }),
                ("messages_threads", new { channel = "sms" }),
            }
        )
        {
            var details = await reader.Refused("FORBIDDEN", tool, arguments);
            Assert.Equal(McpScopes.SmsRead, Text(details, "requiredScope"));
            Assert.DoesNotContain("zebra", details.GetRawText());
        }
        Assert.Equal(
            $"{McpScopes.EmailSend} or {McpScopes.SmsSend}",
            await reader.Missing("messages_send", new { })
        );

        // One that writes drafts for email neither sends them nor writes a text message.
        var writer = await world.Assistant(McpScopes.EmailWrite);
        var draft = await writer.Call(
            "messages_draft_create",
            new
            {
                email = new
                {
                    to = new[] { "sam@example.test" },
                    subject = "The visit",
                    body = "At noon.",
                },
                detail = Why,
                idempotencyKey = "draft",
            }
        );
        await writer.Missing(
            "messages_send",
            new
            {
                draftId = Text(draft, "id"),
                detail = Why,
                idempotencyKey = "1",
            }
        );
        Assert.Equal(
            McpScopes.SmsWrite,
            Text(
                await writer.Refused(
                    "FORBIDDEN",
                    "messages_draft_create",
                    new
                    {
                        sms = new
                        {
                            itemKind = "event",
                            itemId = "event1",
                            text = "At noon.",
                        },
                        detail = Why,
                        idempotencyKey = "2",
                    }
                ),
                "requiredScope"
            )
        );
        Assert.Empty(gmail.Sent);

        // One that only sends answers a message without seeing it or the answer in full.
        var sender = await world.Assistant(McpScopes.EmailSend);
        var blind = await sender.Call("messages_status", new { });
        Assert.Equal(0, blind.GetProperty("unread").GetInt32());
        Assert.Equal(
            0,
            Assert.Single(blind.GetProperty("accounts").EnumerateArray()).GetProperty("messages").GetInt32()
        );
        var reply = new
        {
            threadId = Text(email, "id"),
            reply = new { text = "Behind the house." },
            detail = Why,
            idempotencyKey = "reply",
        };
        var sent = (await sender.Call("messages_reply", reply)).GetRawText();
        Assert.DoesNotContain("Where can I park?", sent);
        Assert.Single(gmail.Sent);
        await sender.Refused(
            "FORBIDDEN",
            "messages_reply",
            reply with
            {
                threadId = Text(sms, "id"),
                idempotencyKey = "other",
            }
        );
        // The names of the version before are gone.
        foreach (var tool in new[] { "mail_send", "mail_search", "sms_send", "sms_threads" })
        {
            using var old = await sender.Request(tool, new { });
            Assert.Equal(HttpStatusCode.Forbidden, old.StatusCode);
        }
    }

    // The IDs of one person mean nothing to another one, on the page and to their assistants, and neither does their address.
    [PlanningFact]
    public async Task AnotherPersonFindsNothingByAnId()
    {
        await using var world = await Start();
        var (gmail, account) = await world.Mailbox();
        gmail.Receives(Sam, "Parking", "Where can I park?");
        await world.Look();
        var thread = Assert.Single(await world.Threads());
        var message = Assert.Single(await world.In(thread));

        var bo = await world.Host.SignIn("bo");
        Guid id;
        await using (var security = PlanningDatabase.SecurityContext(world.Host.Rows))
        {
            id = await security.Users.Where(row => row.Id != world.Id).Select(row => row.Id).SingleAsync();
        }
        var assistant = await HostAssistant.Connect(
            world.Host,
            Machine,
            id,
            McpScopes.EmailRead,
            McpScopes.EmailWrite,
            McpScopes.EmailSend
        );
        foreach (
            var (method, path) in new[]
            {
                ("GET", $"/api/messages/threads/{Text(thread, "id")}"),
                ("GET", $"/api/messages/{Text(message, "id")}"),
                ("GET", $"/api/messages/{Text(message, "id")}/delivery"),
                ("DELETE", $"/api/messages/threads/{Text(thread, "id")}"),
                ("POST", $"/api/messages/mailboxes/{account}/check"),
            }
        )
        {
            await world.Host.Json(bo, method, path, expected: 404);
        }
        await assistant.Refused("NOT_FOUND", "messages_get", new { messageId = Text(message, "id") });
        await assistant.Refused("NOT_FOUND", "messages_thread_get", new { threadId = Text(thread, "id") });
        await assistant.Refused(
            "NOT_FOUND",
            "messages_reply",
            new
            {
                messageId = Text(message, "id"),
                reply = new { text = "Hello." },
                detail = Why,
                idempotencyKey = "reply",
            }
        );
        await assistant.Refused(
            "NOT_FOUND",
            "messages_search",
            new { source = "mailbox", accountId = account }
        );
        var status = await assistant.Call("messages_status", new { });
        Assert.Empty(status.GetProperty("accounts").EnumerateArray());
        Assert.Equal(0, status.GetProperty("unread").GetInt32());
        Assert.Empty(gmail.Sent);
        Assert.Single(await world.Threads());
    }
}
