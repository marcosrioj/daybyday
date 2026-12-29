using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DayByDay.Api.Host.Configuration;
using DayByDay.Api.Mcp;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Sms;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Sms.Constants;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message;
using DayByDay.Sms.Business.Message.Twilio;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Text messages through the real pipeline: the two addresses of the provider on the machine hostname, and the routes of the
// browser with their sign-in, CSRF and admin checks. The provider is synthetic and nothing leaves the machine.
[Collection("planning")]
public sealed class SmsHostTests(PlanningDatabase database)
{
    private const string Machine = FakeTwilio.Hostname;
    private const string Public = "daybyday.example.test";
    private const string Line = "+16045550200";
    private const string Sam = "+15145550220";
    private static readonly string Reference = SmsWebhook.StatusPrefix + new string('a', 32);

    private async Task<BrowserHost> Start(string mode = SmsModes.Live)
    {
        var settings = new SmsTestSettings { [Variables.SmsMode] = mode };
        var host = await BrowserHost.Start(database, new McpIngress(Machine, Public), services =>
            services
                .AddSingleton<IVariables>(settings)
                .AddSingleton(
                    new OAuthOptions { Issuer = $"https://{Machine}", AuthorizeBase = $"https://{Public}" }
                )
                .AddSingleton(
                    new TwilioOptions(
                        FakeTwilio.Account,
                        FakeTwilio.Key,
                        FakeTwilio.Secret,
                        FakeTwilio.Signing,
                        Machine
                    )
                )
        );
        await using var db = PlanningDatabase.SmsContext(host.Rows);
        db.Lines.Add(
            new()
            {
                Id = Guid.NewGuid(),
                Provider = LineEntry.Twilio,
                Label = "Pilot",
                Phone = Line,
                PhoneSid = FakeTwilio.NewSid("PN"),
                ServiceSid = FakeTwilio.Service,
                Country = "CA",
                Status = LineEntry.Active,
                Generation = 1,
                Registration = LineEntry.Unverified,
                RegistrationReference = "",
                Version = 1,
                CreatedUtc = DateTimeOffset.UtcNow,
                UpdatedUtc = DateTimeOffset.UtcNow,
            }
        );
        await db.SaveChangesAsync();
        return host;
    }

    // What Twilio posts, with the signature over this address and these fields.
    private static HttpRequestMessage Post(
        string path,
        IReadOnlyCollection<KeyValuePair<string, string>> fields,
        string? signed = null,
        string? signature = null,
        string host = Machine,
        string address = "192.0.2.1"
    )
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(fields),
        };
        request.Headers.Host = host;
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("CF-Connecting-IP", address);
        request.Headers.Add("I-Twilio-Idempotency-Token", Guid.NewGuid().ToString());
        signature ??= FakeTwilio.Sign(
            signed ?? $"https://{Machine}{path}",
            fields.DistinctBy(field => field.Key).ToDictionary()
        );
        if (signature.Length > 0)
        {
            request.Headers.Add("X-Twilio-Signature", signature);
        }
        return request;
    }

    private static async Task<int> Saved(BrowserHost host)
    {
        await using var db = PlanningDatabase.SmsContext(host.Rows);
        return await db.Receipts.IgnoreQueryFilters().CountAsync();
    }

    [PlanningFact]
    public async Task ASignedMessageIsSavedOnceAndAnsweredWithNothingToSay()
    {
        await using var host = await Start();
        var fields = SmsHarness.Inbound(
            Sam,
            "Bonjour \u00e0 tous & good day = 100% \ud83d\ude00 + more",
            Line
        );
        // A field that Twilio may add one day is part of what it signs.
        fields["SomethingNew"] = "a value with spaces";
        for (var delivery = 0; delivery < 2; delivery++)
        {
            using var response = await host.Send(Post(SmsWebhook.InboundPath, fields));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("<Response/>", await response.Content.ReadAsStringAsync());
            Assert.Equal("text/xml", response.Content.Headers.ContentType!.MediaType);
            Assert.False(response.Headers.Contains("Set-Cookie"));
            Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        }
        Assert.Equal(1, await Saved(host));

        // A status of an attempt that is gone needs no second try either.
        var status = new Dictionary<string, string>
        {
            ["MessageSid"] = FakeTwilio.NewSid(),
            ["MessageStatus"] = "delivered",
            ["AccountSid"] = FakeTwilio.Account,
        };
        using var report = await host.Send(Post(Reference, status));
        Assert.Equal(HttpStatusCode.OK, report.StatusCode);
        Assert.Equal("<Response/>", await report.Content.ReadAsStringAsync());
    }

    [PlanningFact]
    public async Task AnythingThatTheProviderDidNotSignIsRefusedBeforeItCounts()
    {
        await using var host = await Start();
        var fields = SmsHarness.Inbound(Sam, "STOP", Line);
        var address = $"https://{Machine}{SmsWebhook.InboundPath}";
        string Signed(string url, string? secret = null) =>
            secret == null ? FakeTwilio.Sign(url, fields) : FakeTwilio.Sign(url, fields, secret);

        async Task Refused(HttpRequestMessage request, int status = 401)
        {
            using (request)
            {
                using var response = await host.Send(request);
                Assert.Equal(status, (int)response.StatusCode);
                // Not a word about which part was wrong.
                Assert.DoesNotContain("ignature", await response.Content.ReadAsStringAsync());
            }
        }

        await Refused(Post(SmsWebhook.InboundPath, fields, signature: ""));
        await Refused(Post(SmsWebhook.InboundPath, fields, signature: "not a signature"));
        await Refused(Post(SmsWebhook.InboundPath, fields, signature: Signed(address, new string('0', 32))));
        // The API key of the installation signs nothing.
        await Refused(Post(SmsWebhook.InboundPath, fields, signature: Signed(address, FakeTwilio.Secret)));
        // The signature is over the exact public address.
        foreach (
            var other in new[]
            {
                $"http://{Machine}{SmsWebhook.InboundPath}",
                $"https://{Public}{SmsWebhook.InboundPath}",
                $"{address}/",
                $"{address}?x=1",
                $"{address}#rc=2",
                $"https://{Machine}:8082{SmsWebhook.InboundPath}",
                $"https://{Machine}{Reference}",
            }
        )
        {
            await Refused(Post(SmsWebhook.InboundPath, fields, signed: other));
        }
        // One field changed, added, taken away or repeated on the way.
        var signature = Signed(address);
        foreach (
            var change in new Action<Dictionary<string, string>>[]
            {
                changed => changed["Body"] = "START",
                changed => changed["From"] = "+15145550221",
                changed => changed["OptOutType"] = "START",
                changed => changed.Remove("NumSegments"),
            }
        )
        {
            var changed = new Dictionary<string, string>(fields);
            change(changed);
            await Refused(Post(SmsWebhook.InboundPath, changed, signature: signature));
        }
        await Refused(
            Post(
                SmsWebhook.InboundPath,
                [.. fields, KeyValuePair.Create("Body", "START")],
                signature: signature
            )
        );
        // Signed with the right secret, but for another account, service or number.
        foreach (
            var (name, value) in new[]
            {
                ("AccountSid", "AC" + new string('9', 32)),
                ("MessagingServiceSid", "MG" + new string('9', 32)),
                ("To", "+16045550209"),
                ("MessageSid", "XX" + new string('9', 32)),
            }
        )
        {
            await Refused(
                Post(SmsWebhook.InboundPath, new Dictionary<string, string>(fields) { [name] = value })
            );
        }

        // Other forms of a body.
        var json = Post(SmsWebhook.InboundPath, fields, signature: signature);
        json.Content = new StringContent(JsonSerializer.Serialize(fields), Encoding.UTF8, "application/json");
        await Refused(json);
        var parts = Post(SmsWebhook.InboundPath, fields, signature: signature);
        parts.Content = new MultipartFormDataContent { { new StringContent("STOP"), "Body" } };
        await Refused(parts);
        // Refused at its size, before anything looks at the signature.
        var large = SmsHarness.Inbound(Sam, new string('x', SmsWebhook.MaxBytes), Line);
        await Refused(Post(SmsWebhook.InboundPath, large), 400);
        var cookie = Post(SmsWebhook.InboundPath, fields);
        cookie.Headers.Add("Cookie", "a=b");
        await Refused(cookie, 403);
        var bearer = Post(SmsWebhook.InboundPath, fields);
        bearer.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "synthetic");
        await Refused(bearer);
        await Refused(Post(SmsWebhook.InboundPath, fields, host: Public), 403);
        await Refused(Post(SmsWebhook.InboundPath, fields, host: "other.example.test"), 403);
        Assert.Equal(0, await Saved(host));
        await using var db = PlanningDatabase.SmsContext(host.Rows);
        Assert.Equal(0, await db.Suppressions.CountAsync());

        // The same message with its own signature still counts.
        using var good = await host.Send(Post(SmsWebhook.InboundPath, fields));
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
        Assert.Equal(1, await db.Suppressions.CountAsync());
    }

    // An account can sign with a shared key instead of its auth token. Twilio then names the key and the algorithm in a
    // header of its own, which the signature does not cover.
    [PlanningFact]
    public async Task ASharedKeySignsWithTheAlgorithmThatItsHeaderNames()
    {
        await using var host = await Start();
        async Task<int> Status(string? settings, bool sha256, string text)
        {
            var fields = SmsHarness.Inbound(Sam, text, Line);
            var address = $"https://{Machine}{SmsWebhook.InboundPath}";
            using var request = Post(
                SmsWebhook.InboundPath,
                fields,
                signature: FakeTwilio.Sign(address, fields, sha256: sha256)
            );
            if (settings != null)
            {
                request.Headers.TryAddWithoutValidation("X-Twilio-Webhooks-Signature-Settings", settings);
            }
            using var response = await host.Send(request);
            return (int)response.StatusCode;
        }

        Assert.Equal(200, await Status("key=synthetic,algorithm=HMAC_SHA256", sha256: true, "One"));
        Assert.Equal(200, await Status("key=synthetic,algorithm=HMAC_SHA1", sha256: false, "Two"));
        Assert.Equal(2, await Saved(host));

        Assert.Equal(401, await Status(null, sha256: true, "Three"));
        Assert.Equal(401, await Status("key=synthetic,algorithm=HMAC_SHA256", sha256: false, "Four"));
        Assert.Equal(401, await Status("key=synthetic,algorithm=HMAC_SHA1", sha256: true, "Five"));
        // A name that is not known never makes the check weaker, and never fails in another way.
        foreach (
            var settings in new[] { "key=synthetic,algorithm=NONE", "key=synthetic,algorithm=", ",=,", "x" }
        )
        {
            Assert.Equal(401, await Status(settings, sha256: true, "Six"));
        }
        Assert.Equal(2, await Saved(host));
    }

    // An HTTP client tidies an address before it sends it, so these are written by hand.
    [PlanningFact]
    public async Task OnlyTheExactRequestLineIsAnAddress()
    {
        await using var host = await Start();
        var body = "Body=STOP";
        foreach (
            var target in new[]
            {
                "/api/sms/inbound/",
                "/api/sms/inbound?x=1",
                "/api/sms/inbound?",
                "/api/sms/%69nbound",
                "/api/sms/./inbound",
                "/api/sms/../sms/inbound",
                "//api/sms/inbound",
                "/API/sms/inbound",
                "/api/sms/Inbound",
                "/api/sms/inbound%2f",
                "/api/sms/status/",
                "/api/sms/status",
                "/api/sms/status/" + new string('A', 32),
                "/api/sms/status/" + new string('a', 31),
                "/api/sms/status/" + new string('a', 33),
                "/api/sms/status/" + new string('a', 32) + "/x",
                "/api/sms/status/%61" + new string('a', 31),
                $"https://{Machine}/api/sms/inbound",
                // The rest of the feature is for a signed-in browser.
                "/api/sms",
                "/api/sms/threads",
                "/api/sms/run",
                "/api/admin/sms",
            }
        )
        {
            Assert.Equal(403, await Raw(host, "POST", target, body));
        }
        foreach (var method in new[] { "GET", "PUT", "DELETE", "HEAD", "OPTIONS" })
        {
            Assert.Equal(403, await Raw(host, method, SmsWebhook.InboundPath, ""));
        }
        // The exact ones come as far as the check of the signature.
        Assert.Equal(401, await Raw(host, "POST", SmsWebhook.InboundPath, body));
        Assert.Equal(401, await Raw(host, "POST", Reference, body));
        Assert.Equal(0, await Saved(host));
    }

    private static async Task<int> Raw(BrowserHost host, string method, string target, string body)
    {
        using var socket = new TcpClient();
        await socket.ConnectAsync(host.Address.Host, host.Address.Port);
        await using var stream = socket.GetStream();
        await stream.WriteAsync(
            Encoding.ASCII.GetBytes(
                $"{method} {target} HTTP/1.1\r\nHost: {Machine}\r\nX-Forwarded-Proto: https\r\n"
                    + "CF-Connecting-IP: 192.0.2.1\r\nContent-Type: application/x-www-form-urlencoded\r\n"
                    + $"X-Twilio-Signature: AAAAAAAAAAAAAAAAAAAAAAAAAAA=\r\nContent-Length: {body.Length}\r\n"
                    + $"Connection: close\r\n\r\n{body}"
            )
        );
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var line = await reader.ReadLineAsync();
        return int.Parse(line!.Split(' ')[1]);
    }

    [PlanningFact]
    public async Task AFloodFromOneAddressDoesNotKeepTheProviderOut()
    {
        await using var host = await Start();
        var fields = SmsHarness.Inbound(Sam, "Hello", Line);
        var limited = 0;
        await Parallel.ForEachAsync(
            Enumerable.Range(0, 640),
            new ParallelOptions { MaxDegreeOfParallelism = 16 },
            async (_, _) =>
            {
                using var response = await host.Send(
                    Post(SmsWebhook.InboundPath, fields, signature: "wrong", address: "198.51.100.7")
                );
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    Interlocked.Increment(ref limited);
                }
                else
                {
                    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                }
            }
        );
        Assert.InRange(limited, 1, 40);
        using var good = await host.Send(Post(SmsWebhook.InboundPath, fields));
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
    }

    // ---- the routes of the browser ----

    private static readonly (string Method, string Path)[] AdminRoutes =
    [
        ("GET", "/api/admin/sms"),
        ("POST", "/api/admin/sms/lines"),
        ("PUT", $"/api/admin/sms/lines/{Guid.Empty}"),
        ("PUT", $"/api/admin/sms/lines/{Guid.Empty}/assignment"),
        ("DELETE", $"/api/admin/sms/lines/{Guid.Empty}/assignment"),
        ("POST", "/api/admin/sms/release"),
        ("PUT", "/api/admin/sms/charges"),
        ("POST", "/api/admin/sms/maintenance"),
    ];

    [PlanningFact]
    public async Task EveryBrowserRouteNeedsASessionAndEveryWriteItsToken()
    {
        await using var host = await Start();
        var user = await host.SignIn("ana");
        var routes = host
            .Services.GetServices<Microsoft.AspNetCore.Routing.EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(route =>
                route.RoutePattern.RawText!.Contains("api/sms")
                || route.RoutePattern.RawText.Contains("admin/sms")
            )
            .SelectMany(route =>
                route
                    .Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()!
                    .HttpMethods.Select(method => (Method: method, Path: "/" + route.RoutePattern.RawText))
            )
            .Where(route => !SmsWebhook.IsNear(route.Path))
            .Select(route =>
                (
                    route.Method,
                    Path: System.Text.RegularExpressions.Regex.Replace(
                        route.Path,
                        @"\{itemKind\}|\{[^}]+\}",
                        match => match.Value == "{itemKind}" ? "event" : Guid.Empty.ToString()
                    )
                )
            )
            .Distinct()
            .ToArray();
        Assert.True(routes.Length >= 35, $"{routes.Length} routes");
        Assert.Subset(routes.ToHashSet(), AdminRoutes.ToHashSet());
        foreach (var (method, path) in routes)
        {
            using var stranger = new HttpRequestMessage(new HttpMethod(method), path);
            stranger.Headers.Host = "localhost:7443";
            using var refused = await host.Send(stranger);
            Assert.True(
                refused.StatusCode == HttpStatusCode.Unauthorized,
                $"{method} {path} {refused.StatusCode}"
            );
            if (method == "GET")
            {
                continue;
            }
            using var forged = new HttpRequestMessage(new HttpMethod(method), path);
            forged.Headers.Host = "localhost:7443";
            forged.Headers.Add("Origin", "https://localhost:7443");
            forged.Headers.Add("Cookie", user.Cookies);
            using var denied = await host.Send(forged);
            Assert.True(
                denied.StatusCode == HttpStatusCode.Forbidden,
                $"{method} {path} {denied.StatusCode}"
            );
        }
    }

    [PlanningFact]
    public async Task AdminRoutesNeedTheRoleAndNoRecordOfAnotherUserIsFound()
    {
        await using var host = await Start();
        var user = await host.SignIn("ana");
        foreach (var (method, path) in AdminRoutes)
        {
            var body = method is "GET" or "DELETE" ? null : new { };
            var refused = await host.Json(user, method, path, body, 403);
            Assert.Equal("admin_only", refused.GetProperty("errorCode").GetString());
        }
        var status = await host.Json(user, "GET", "/api/sms");
        Assert.Equal("no_number", status.GetProperty("problem").GetString());
        await host.Json(user, "GET", $"/api/sms/threads/{Guid.NewGuid()}", expected: 404);
        await host.Json(user, "GET", $"/api/sms/messages/{Guid.NewGuid()}/delivery", expected: 404);
        await host.Json(user, "GET", $"/api/sms/drafts/{Guid.NewGuid()}", expected: 404);
        await host.Json(
            user,
            "POST",
            $"/api/sms/drafts/{Guid.NewGuid()}/send",
            new { approval = new string('a', 32) },
            404
        );
        // A body outside the contract never reaches the feature.
        await host.Json(user, "POST", "/api/sms/verifications", new { number = 5 }, 400);

        await using (var security = PlanningDatabase.SecurityContext(host.Rows))
        {
            await security.Users.ExecuteUpdateAsync(set => set.SetProperty(row => row.Role, UserRoles.Admin));
        }
        var overview = await host.Json(user, "GET", "/api/admin/sms");
        Assert.Equal("live", overview.GetProperty("mode").GetString());
        Assert.DoesNotContain(Line, overview.GetRawText());
    }

    // ---- one message from the first setting to an assistant ----

    // The whole path over HTTP in simulation: an admin sets the number up, a person connects a phone and records a consent,
    // and an assistant with the three permissions drafts and sends. The words stay out of every tool that covers more.
    [PlanningFact]
    public async Task APersonSetsTextMessagesUpAndAnAssistantSendsOnlyWhatWasApproved()
    {
        await using var host = await Start(SmsModes.Simulation);
        var user = await host.SignIn("ana");
        Guid id;
        await using (var security = PlanningDatabase.SecurityContext(host.Rows))
        {
            id = await security.Users.Select(row => row.Id).SingleAsync();
            await security.Users.ExecuteUpdateAsync(set => set.SetProperty(row => row.Role, UserRoles.Admin));
        }
        var line = await host.Json(
            user,
            "POST",
            "/api/admin/sms/lines",
            new { provider = "simulated", label = "Pilot" },
            201
        );
        await host.Json(
            user,
            "PUT",
            $"/api/admin/sms/lines/{line.GetString()}/assignment",
            new { userId = id, suspended = false }
        );
        // What the worker does at its first tick.
        await host.Json(user, "POST", "/api/admin/sms/maintenance");
        const string notice = SmsNotice.Version;
        var verification = await host.Json(
            user,
            "POST",
            "/api/sms/verifications",
            new
            {
                number = "+1 416 555 0110",
                agreed = true,
                noticeVersion = notice,
            },
            201
        );
        var status = await host.Json(user, "GET", "/api/sms");
        var passcode = status.GetProperty("verification").GetProperty("simulatedCode").GetString();
        await host.Json(
            user,
            "POST",
            $"/api/sms/verifications/{verification.GetString()}/check",
            new { code = passcode, zone = Noon() }
        );
        await host.Json(
            user,
            "PUT",
            "/api/sms/settings",
            new
            {
                version = 1,
                zone = Noon(),
                quietFrom = "00:00",
                quietTo = "00:00",
                leadMinutes = 60,
                dayTime = "09:00",
                senderName = "Ana Sample",
                reminders = true,
                commands = true,
                forwarding = true,
                previews = true,
                paused = false,
                noticeVersion = notice,
            }
        );
        var guest = await host.Json(
            user,
            "POST",
            "/api/sms/participants",
            new
            {
                name = "Samantha Quill",
                number = "+1 514 555 0120",
                language = "en",
            },
            201
        );
        await host.Json(
            user,
            "POST",
            $"/api/sms/participants/{guest.GetString()}/consents",
            new
            {
                granted = true,
                method = "email",
                obtainedUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                evidence = "Synthetic email",
                noticeVersion = notice,
            },
            201
        );
        var start = DateTimeOffset.UtcNow.AddDays(2);
        var visit = await host.Json(
            user,
            "POST",
            "/api/planning/calendar",
            new
            {
                id = Guid.NewGuid().ToString("N"),
                title = "Lunch",
                description = "",
                zone = "UTC",
                startUtc = start,
                endUtc = start.AddHours(1),
            }
        );

        var assistant = await Token(
            host,
            id,
            McpScopes.SmsRead,
            McpScopes.SmsWrite,
            McpScopes.SmsSend,
            McpScopes.PlanningRead,
            McpScopes.KnowledgeRead,
            McpScopes.ActivityRead
        );
        var cursor = (await Tool(host, id, assistant, "changes_since", new { }))
            .GetProperty("cursor")
            .GetString();
        var draft = await Tool(
            host,
            id,
            assistant,
            "sms_draft_create",
            new
            {
                draft = new
                {
                    itemKind = "event",
                    itemId = visit.GetString(),
                    participantId = guest.GetString(),
                    text = "Bring the zebra papers",
                },
                detail = "The user asked to write to the guest.",
                idempotencyKey = "draft-1",
            }
        );
        var preview = draft.GetProperty("preview");
        Assert.EndsWith("0120", preview.GetProperty("maskedRecipient").GetString());
        async Task<JsonElement> Send(string approval, string key) =>
            await Tool(
                host,
                id,
                assistant,
                "sms_send",
                new
                {
                    draftId = draft.GetProperty("id").GetString(),
                    approval,
                    detail = "The user agreed to this text.",
                    idempotencyKey = key,
                },
                false
            );
        var wrong = await Send(new string('b', 32), "send-0");
        Assert.Contains("APPROVAL_REQUIRED", wrong.GetRawText());
        var sent = await Send(preview.GetProperty("approval").GetString()!, "send-1");
        Assert.Contains("pending", sent.GetRawText());
        // Another key for the same approved draft is the same message.
        Assert.Contains(
            "pending",
            (await Send(preview.GetProperty("approval").GetString()!, "send-2")).GetRawText()
        );
        await host.Json(user, "POST", "/api/sms/run");

        // Words of a search travel in a header, also those with accents, and one in the address finds nothing more.
        Assert.Empty(Threads(await Search(host, user, "z\u00e8bre")));
        var thread = Assert.Single(Threads(await Search(host, user, "z\u00e9bra")));
        Assert.Single(Threads(await host.Json(user, "GET", "/api/sms/threads?search=nothing")));
        var messages = (
            await host.Json(user, "GET", $"/api/sms/threads/{thread.GetProperty("id").GetString()}")
        ).GetProperty("messages");
        var message = Assert.Single(messages.EnumerateArray());
        Assert.Equal(
            ("accepted", "mcp", "Muse"),
            (
                message.GetProperty("state").GetString(),
                message.GetProperty("source").GetString(),
                message.GetProperty("agent").GetString()
            )
        );
        // The person tries the replies and needs the code, which no assistant sees.
        var code = SmsCode(message.GetProperty("text").GetString()!);
        var read = await Tool(
            host,
            id,
            assistant,
            "sms_get",
            new { threadId = thread.GetProperty("id").GetString() }
        );
        Assert.Contains("zebra", read.GetRawText());
        Assert.DoesNotContain(code, read.GetRawText());

        // Nothing of a text message in the tools that cover several areas, in the activity or in the search of the page.
        foreach (
            var (tool, arguments) in new (string, object)[]
            {
                ("today_context", new { zone = "UTC" }),
                ("search_all", new { query = "zebra" }),
                ("changes_since", new { cursor }),
                ("activity_list", new { }),
            }
        )
        {
            var result = (await Tool(host, id, assistant, tool, arguments)).GetRawText();
            foreach (var secret in new[] { "zebra papers", "Quill", "5550120", code })
            {
                Assert.DoesNotContain(secret, result);
            }
        }
        Assert.DoesNotContain(
            "zebra",
            (await host.Json(user, "GET", "/api/overview/search?query=zebr"))
                .GetRawText()
                .Replace("\"zebr\"", "")
        );
        // Without these permissions the tools do not exist.
        var reader = await Token(host, id, McpScopes.PlanningRead);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await Rpc(host, id, reader, "sms_threads", new { })).StatusCode
        );
    }

    // The page of conversations with these words, as the web app asks for it.
    private static async Task<JsonElement> Search(BrowserHost host, BrowserHost.Browser user, string words)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/sms/threads");
        request.Headers.Host = "localhost:7443";
        request.Headers.Add("Cookie", user.Cookies);
        request.Headers.Add("DayByDay-Search", Uri.EscapeDataString(words));
        using var response = await host.Send(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static JsonElement[] Threads(JsonElement page) => [.. page.GetProperty("items").EnumerateArray()];

    // A time zone where it is about noon now, so that the quiet hours of a participant never hold a message of a test that
    // runs on the real clock.
    private static string Noon()
    {
        var ahead = 12 - DateTimeOffset.UtcNow.Hour;
        return ahead == 0 ? "Etc/GMT"
            : ahead > 0 ? $"Etc/GMT-{ahead}"
            : $"Etc/GMT+{-ahead}";
    }

    private static string SmsCode(string text) =>
        System.Text.RegularExpressions.Regex.Match(text, "CONFIRM ([A-Z0-9]{6})").Groups[1].Value
            is { Length: 6 } code
            ? code
            : throw new InvalidOperationException("The message has no code.");

    // An access token of an assistant that this user approved.
    private static async Task<string> Token(BrowserHost host, Guid user, params string[] scopes)
    {
        const string redirect = "https://client.example.test/callback";
        const string verifier = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQ0123456789";
        var challenge = Convert
            .ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        var resource = $"https://{Machine}{McpAddress.Path(user)}";
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ActingUser>().Id = user;
        var service = scope.ServiceProvider.GetRequiredService<IOAuthService>();
        var registered = JsonDocument.Parse(
            await service.Register(new("Muse", [redirect], null, null, null), default)
        );
        var client = registered.RootElement.GetProperty("client_id").GetString()!;
        var location = await service.Authorize(
            new(client, redirect, "code", string.Join(' ', scopes), "s", challenge, "S256", resource),
            default
        );
        var approved = await service.Decide(
            location[(location.LastIndexOf('/') + 1)..],
            new(true, scopes, false),
            default
        );
        var code = QueryHelpers.ParseQuery(new Uri(approved).Query)["code"].ToString();
        var tokens = JsonDocument.Parse(
            await service.Token(
                new("authorization_code", code, redirect, client, verifier, null, null, null),
                default
            )
        );
        return tokens.RootElement.GetProperty("access_token").GetString()!;
    }

    private static async Task<HttpResponseMessage> Rpc(
        BrowserHost host,
        Guid user,
        string token,
        string tool,
        object arguments
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, McpAddress.Path(user))
        {
            Content = System.Net.Http.Json.JsonContent.Create(
                new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "tools/call",
                    @params = new { name = tool, arguments },
                }
            ),
        };
        request.Headers.Host = Machine;
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("CF-Connecting-IP", "192.0.2.1");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        return await host.Send(request);
    }

    private static async Task<JsonElement> Tool(
        BrowserHost host,
        Guid user,
        string token,
        string tool,
        object arguments,
        bool succeeds = true
    )
    {
        using var response = await Rpc(host, user, token, tool, arguments);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            text = text.Split('\n').First(row => row.StartsWith("data:", StringComparison.Ordinal))[5..];
        }
        var result = JsonDocument.Parse(text).RootElement.GetProperty("result").Clone();
        if (!succeeds)
        {
            return result;
        }
        Assert.False(result.TryGetProperty("isError", out var failed) && failed.GetBoolean(), text);
        return result.GetProperty("structuredContent");
    }
}
