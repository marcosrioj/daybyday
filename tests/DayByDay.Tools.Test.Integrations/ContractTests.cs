using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using DayByDay.Tools.Integrations;
using Xunit;

namespace DayByDay.Tools.Test.Integrations;

public sealed class ContractTests
{
    private sealed class Scripted(Func<HttpRequestMessage, int, HttpResponseMessage> reply)
        : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(reply(request, ++Calls));
    }

    private static HttpResponseMessage Json(object payload) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(payload) };

    private static Grant Access =>
        new()
        {
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1),
            Client = "test",
            Access = "example",
            Subject = "owner",
            Scopes = ["resource.invoke", "chatgpt.tokens.use.direct"],
        };

    [Fact]
    public async Task GoogleReplacesOnlyRemoteSnapshotAfterGoneAndPaginates()
    {
        using var script = new Scripted(
            (request, call) =>
            {
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                var query = request.RequestUri!.Query;
                if (call == 1)
                {
                    Assert.Contains("syncToken=expired", query);
                    return new(HttpStatusCode.Gone);
                }
                Assert.DoesNotContain("syncToken", query);
                if (call == 2)
                {
                    return Json(
                        new { items = new[] { new { id = "1", etag = "a" } }, nextPageToken = "p+q" }
                    );
                }

                Assert.Contains("pageToken=p%2Bq", query);
                return Json(
                    new
                    {
                        items = new[] { new { id = "1", etag = "b" }, new { id = "2", etag = "c" } },
                        nextSyncToken = "fresh",
                    }
                );
            }
        );
        using var http = new HttpClient(script);
        var snapshot = new CalendarDelta(
            new Dictionary<Occurrence, RemoteEvent>
            {
                [new("google", "work", "prev", "")] = new("v1", "old"),
            },
            "expired"
        );
        var google = new GoogleCalendar(http, Access);
        var fresh = await google.FetchAsync("work", snapshot, default);
        Assert.Single(snapshot.Events);
        Assert.Equal("fresh", fresh.Cursor);
        Assert.Equal(2, fresh.Events.Count);
        Assert.Equal("b", fresh.Events[new("google", "work", "1", "")].ETag);
        await Assert.ThrowsAsync<ProviderError>(() => google.FetchAsync("other", snapshot, default));
        Assert.Equal(3, script.Calls);
    }

    [Fact]
    public async Task DavChecksDiscoveryAndRejectsEntities()
    {
        using var script = new Scripted(
            (request, call) =>
            {
                Assert.Equal("PROPFIND", request.Method.Method);
                var body =
                    call == 1
                        ? """
                            <multistatus xmlns="DAV:"><response><propstat><prop>
                            <current-user-principal><href>https://outside.test/</href></current-user-principal>
                            </prop><status>HTTP/1.1 200 OK</status></propstat></response></multistatus>
                            """
                        : """<!DOCTYPE doc [<!ENTITY t SYSTEM "file:///invalid">]><doc>&t;</doc>""";
                return new(HttpStatusCode.MultiStatus)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/xml"),
                };
            }
        );
        using var http = new HttpClient(script);
        var apple = new AppleCalendar(http, "fixture", "aaaa-bbbb-cccc-dddd");
        await Assert.ThrowsAsync<ProviderError>(() => apple.ListAsync(default));
        await Assert.ThrowsAsync<XmlException>(() => apple.ListAsync(default));
        Assert.Equal(2, script.Calls);
    }

    [Fact]
    public void DavRecurrenceOverridesAreDistinct()
    {
        const string series = "BEGIN:VEVENT\r\nUID:ser\r\n ies\r\nEND:VEVENT";
        const string occurrence =
            "BEGIN:VEVENT\r\nUID:series\r\nRECURRENCE-ID;VALUE=DATE:20270101\r\nEND:VEVENT";
        var items = AppleCalendar.Keys("home", series + "\r\n" + occurrence).ToArray();

        Assert.Equal(2, items.Length);
        Assert.Equal(items[0].Uid, items[1].Uid);
        Assert.NotEqual(items[0], items[1]);
    }

    [Fact]
    public void SignatureBindsManifestBackupAndRecipient()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = key.ExportSubjectPublicKeyInfoPem();
        var data = "age-encryption.org/v1\nsample"u8.ToArray();
        var id = Guid.NewGuid();
        var payload = JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                id,
                format = 1,
                sha256 = Convert.ToHexStringLower(SHA256.HashData(data)),
                size = data.Length,
                keyId = "kid",
            }
        );
        var signature = key.SignData(
            payload,
            HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence
        );
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new { payload, signature });
        var pair = BackupPair.Verify(id, publicKey, "kid", manifest, data);
        Assert.Equal([$"{id:D}.age", $"{id:D}.json"], pair.Parts().Select(p => p.Name).ToArray());
        Assert.Throws<ProviderError>(() => BackupPair.Verify(id, publicKey, "kid", manifest, data[..^1]));
        Assert.Throws<ProviderError>(() =>
            BackupPair.Verify(Guid.NewGuid(), publicKey, "kid", manifest, data)
        );
        Assert.Throws<ProviderError>(() => BackupPair.Verify(id, publicKey, "other", manifest, data));
        using var wrong = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Throws<ProviderError>(() =>
            BackupPair.Verify(id, wrong.ExportSubjectPublicKeyInfoPem(), "kid", manifest, data)
        );
    }

    [Fact]
    public async Task GraphRejectsFolderMovedToAnotherDriveBeforeUpload()
    {
        using var http = new HttpClient(
            new Scripted(
                (request, call) =>
                {
                    Assert.DoesNotContain("approot", request.RequestUri!.AbsoluteUri);
                    Assert.Equal(HttpMethod.Get, request.Method);
                    return call == 1
                        ? Json(
                            new
                            {
                                driveType = "personal",
                                id = "a",
                                owner = new { user = new { id = "me" } },
                            }
                        )
                        : Json(
                            new
                            {
                                id = "folder",
                                name = "daybyday",
                                folder = new { },
                                parentReference = new { driveId = "b", path = "/drive/root:/Documents/Apps" },
                            }
                        );
                }
            )
        );
        await Assert.ThrowsAsync<ProviderError>(() =>
            new OneDrive(http, Access, TimeProvider.System).ResolveAsync(default)
        );
    }

    [Fact]
    public async Task GraphResumesWithNoBearerThenChecksCiphertextAndReconcilesReplay()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var id = Guid.NewGuid();
        var data = new byte[5242881];
        "age-encryption.org/v1\n"u8.CopyTo(data);
        var payload = JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                id,
                format = 1,
                sha256 = Convert.ToHexStringLower(SHA256.HashData(data)),
                size = data.Length,
                keyId = "kid",
            }
        );
        var signature = key.SignData(
            payload,
            HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence
        );
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new { payload, signature });
        var pair = BackupPair.Verify(id, key.ExportSubjectPublicKeyInfoPem(), "kid", manifest, data);
        var uploaded = new List<string>();
        var retried = false;
        int requests = 0;
        using var script = new Scripted(
            (request, _) =>
            {
                var uri = request.RequestUri!;
                var name = uri.Segments.Last();
                var bytes = name.EndsWith(".age", StringComparison.Ordinal) ? data : manifest;
                if (uri.Host == "graph.microsoft.com")
                {
                    Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                    if (name == "drive")
                    {
                        return Json(
                            new
                            {
                                driveType = "personal",
                                id = "drive",
                                owner = new { user = new { id = "me" } },
                            }
                        );
                    }

                    if (name == "daybyday")
                    {
                        return Json(
                            new
                            {
                                id = "folder",
                                name,
                                folder = new { },
                                parentReference = new
                                {
                                    driveId = "drive",
                                    path = "/drive/root:/Documents/Apps",
                                },
                            }
                        );
                    }

                    if (name == "createUploadSession")
                    {
                        var part = uri.Segments[^2].TrimEnd('/', ':');
                        return Json(
                            new
                            {
                                uploadUrl = $"https://test.1drv.com/up/{part}",
                                expirationDateTime = DateTimeOffset.UtcNow.AddMinutes(15),
                            }
                        );
                    }
                    if (!uploaded.Contains(name))
                    {
                        return new(HttpStatusCode.NotFound);
                    }

                    return Json(
                        new Dictionary<string, object>
                        {
                            ["id"] = "file",
                            ["name"] = name,
                            ["file"] = new { },
                            ["size"] = bytes.Length,
                            ["parentReference"] = new { id = "folder", driveId = "drive" },
                            ["@microsoft.graph.downloadUrl"] = $"https://test.1drv.com/get/{name}",
                        }
                    );
                }
                Assert.Null(request.Headers.Authorization);
                if (request.Method == HttpMethod.Put)
                {
                    requests++;
                    if (!retried)
                    {
                        retried = true;
                        Assert.Equal(0, request.Content?.Headers.ContentRange?.From);
                        return new(HttpStatusCode.TooManyRequests)
                        {
                            Headers = { RetryAfter = new(TimeSpan.Zero) },
                        };
                    }
                    Assert.Equal(
                        uploaded.Count == 0 ? 5242880 : 0,
                        request.Content?.Headers.ContentRange?.From
                    );
                    uploaded.Add(name);
                    return Json(new { id = "file" });
                }
                Assert.Equal(HttpMethod.Get, request.Method);
                if (uri.Segments[1] == "up/")
                {
                    return Json(new { nextExpectedRanges = new[] { "5242880-" } });
                }

                var body = new ByteArrayContent(bytes);
                body.Headers.ContentType = new("application/octet-stream");
                return new(HttpStatusCode.OK) { Content = body };
            }
        );
        using var http = new HttpClient(script);
        var grant = new Grant
        {
            Access = "sample",
            Client = "client",
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1),
            Scopes = ["Files.ReadWrite"],
        };
        var drive = new OneDrive(http, grant, TimeProvider.System);
        for (int i = 0; i < 2; i++)
        {
            await drive.UploadAsync(new("me", "drive", "folder"), pair, default);
        }

        Assert.Equal([$"{id:D}.age", $"{id:D}.json"], uploaded.ToArray());
        Assert.Equal(3, requests);
    }

    [Theory]
    [InlineData("""["medium","max","ultra"]""", "max")]
    [InlineData("""[{"effort":"high"},{"effort":"xhigh"}]""", "xhigh")]
    [InlineData("""["high","unknown"]""", null)]
    [InlineData("""["persistent"]""", null)]
    public void CatalogDoesNotGuessCapabilities(string levels, string? expected)
    {
        var model = JsonElement.Parse("{\"supported_reasoning_levels\":" + levels + "}");
        Assert.Equal(expected, ChatPlan.Highest(model));
    }

    [Theory]
    [InlineData("""{"order":["a","b"]}""", "ok")]
    [InlineData("""{"order":["a","a"]}""", "invalid_schema")]
    [InlineData("""{"order":["a","unknown"]}""", "invalid_schema")]
    [InlineData("""{"order":["a","b"],"tool":"delete"}""", "invalid_schema")]
    [InlineData("""{"order":["a","b"],"order":["b","a"]}""", "invalid_schema")]
    public void TerminalOnlyAcceptsPermutationOfKnownIds(string text, string expected)
    {
        var message = new
        {
            type = "message",
            role = "assistant",
            status = "completed",
            content = new[] { new { type = "output_text", text } },
        };
        var terminal = JsonSerializer.Serialize(
            new
            {
                type = "response.completed",
                response = new { status = "completed", output = new[] { message } },
            }
        );
        var events = "data: " + terminal + "\n\n";
        if (expected == "ok")
        {
            Assert.Equal(["a", "b"], ChatPlan.ParseStream(events).Order);
        }
        else
        {
            Assert.Equal(expected, Assert.Throws<ProviderError>(() => ChatPlan.ParseStream(events)).Message);
        }
    }

    [Theory]
    [InlineData("response.output_text.delta", "outcome_unknown")]
    [InlineData("response.refusal.done", "refused")]
    [InlineData("response.incomplete", "incomplete")]
    [InlineData("error", "quota")]
    public async Task LostOrRejectedInferenceCannotReplay(string type, string category)
    {
        var profile = new ChatProfile { Client = "test", Subject = "owner" };
        var receipts = new List<PlanReceipt>();
        Task Save()
        {
            receipts.Add(profile.Last!);
            return Task.CompletedTask;
        }
        using var script = new Scripted(
            (request, _) =>
            {
                Assert.Equal("outcome_unknown", receipts.Single().State);
                var payload = JsonSerializer.Serialize(
                    new { type, code = "subscription_sharing_usage_limit_exceeded" }
                );
                return new(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "data: " + payload + "\n\ndata: [DONE]\n\n",
                        Encoding.UTF8,
                        "text/event-stream"
                    ),
                };
            }
        );
        using var http = new HttpClient(script);
        var plan = new ChatPlan(http, Access, TimeProvider.System);
        Task Act() => plan.SuggestAsync(new("test", "test", "high"), profile, Save, default);
        Assert.Equal(category, (await Assert.ThrowsAsync<ProviderError>(Act)).Message);
        Assert.Equal(category, profile.Last?.State);
        Assert.Equal("daily_limit", (await Assert.ThrowsAsync<ProviderError>(Act)).Message);
        Assert.Equal(1, script.Calls);
    }
}
