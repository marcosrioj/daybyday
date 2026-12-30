using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages;

// A Gmail whose mailboxes keep what happens to them: messages with their labels, conversations, drafts and the record of
// changes. It answers the calls of the adapter the way the service does, for the mailbox that the token opens. The adapter
// reads several messages at a time, so everything happens under one lock.
internal sealed class FakeGmail : HttpMessageHandler
{
    // What the installation answers to, for the notices of new mail.
    public const string Hostname = "mcp.example.test";

    private const string Root = "/gmail/v1/users/me";
    private readonly Lock gate = new();
    private readonly Dictionary<string, FakeMailbox> mailboxes = [];
    private readonly List<string> calls = [];
    private readonly List<Fault> faults = [];

    // What goes wrong with the next call of a kind. Without a status the connection breaks. Done says that the service had
    // done the work by then.
    private sealed record Fault(string Call, HttpStatusCode? Status, bool Done);

    public required Func<DateTimeOffset> Now { get; init; }

    // Runs before the service answers, for what happens in the middle of a request.
    public Func<string, Task>? During { get; set; }

    // Every call as "METHOD /path", oldest first.
    public string[] Calls
    {
        get
        {
            lock (gate)
            {
                return [.. calls];
            }
        }
    }

    public int Count(string call) => Calls.Count(item => item.StartsWith(call, StringComparison.Ordinal));

    public void Forget()
    {
        lock (gate)
        {
            calls.Clear();
        }
    }

    // The mailbox of an address, which is empty when nobody opened it before.
    public FakeMailbox Mailbox(string address)
    {
        lock (gate)
        {
            if (mailboxes.Values.FirstOrDefault(item => item.Address == address) is { } found)
            {
                return found;
            }
            var mailbox = new FakeMailbox(address, Now);
            mailboxes[mailbox.Token] = mailbox;
            return mailbox;
        }
    }

    // The service refuses the next call that starts like this.
    public void Refuse(string call, HttpStatusCode status) => Fail(new(call, status, false));

    // The next call that starts like this never reaches the service.
    public void Drop(string call) => Fail(new(call, null, false));

    // The service does what the next call that starts like this asks for, and nobody hears its answer.
    public void Lose(string call) => Fail(new(call, null, true));

    private void Fail(Fault fault)
    {
        lock (gate)
        {
            faults.Add(fault);
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken ct
    )
    {
        var url = request.RequestUri!;
        Assert.Equal(("https", "gmail.googleapis.com"), (url.Scheme, url.Host));
        var upload = url.AbsolutePath.StartsWith("/upload/", StringComparison.Ordinal);
        var path = url.AbsolutePath[((upload ? "/upload" : "") + Root).Length..];
        var call = $"{request.Method} {(upload ? "/upload" : "")}{path}";
        var content = request.Content == null ? [] : await request.Content.ReadAsByteArrayAsync(ct);
        var type = request.Content?.Headers.ContentType?.ToString() ?? "";
        lock (gate)
        {
            calls.Add(call);
        }
        if (During is { } during)
        {
            await during(call);
        }
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            var fault = faults.FirstOrDefault(item => call.StartsWith(item.Call, StringComparison.Ordinal));
            if (fault != null)
            {
                faults.Remove(fault);
            }
            if (fault is { Done: false })
            {
                return fault.Status is { } status
                    ? new HttpResponseMessage(status)
                    : throw new HttpRequestException("The connection broke.");
            }
            var token = request.Headers.Authorization is { Scheme: "Bearer", Parameter: { } value }
                ? value
                : "";
            if (!mailboxes.TryGetValue(token, out var mailbox) || mailbox.Revoked)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }
            var answer = new FakeGmailRequest(
                mailbox,
                request.Method,
                path,
                upload,
                url.Query,
                type,
                content
            ).Answer();
            return fault == null ? answer : throw new HttpRequestException("The answer was lost.");
        }
    }
}

// One call of the REST API over one mailbox.
internal sealed class FakeGmailRequest(
    FakeMailbox mailbox,
    HttpMethod method,
    string path,
    bool upload,
    string search,
    string type,
    byte[] content
)
{
    private readonly Dictionary<string, StringValues> query = QueryHelpers.ParseQuery(search);
    private readonly string[] parts = path.Trim('/').Split('/');

    public HttpResponseMessage Answer()
    {
        try
        {
            return parts[0] switch
            {
                "profile" => Reply(new { emailAddress = mailbox.Address, historyId = Text(mailbox.Record) }),
                "history" => History(),
                "watch" => Watch(),
                "stop" => Stop(),
                "messages" => Messages(),
                "threads" => Threads(),
                "labels" => Labels(),
                "drafts" => Drafts(),
                _ => Status(HttpStatusCode.NotFound),
            };
        }
        catch (KeyNotFoundException)
        {
            return Status(HttpStatusCode.NotFound);
        }
    }

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status);

    private static HttpResponseMessage Reply(object body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    private static string Text(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    private string? Asked(string name) => query.TryGetValue(name, out var value) ? value.ToString() : null;

    private int Limit(int standard) =>
        Asked("maxResults") is { } value ? int.Parse(value, CultureInfo.InvariantCulture) : standard;

    private JsonElement Json => JsonSerializer.Deserialize<JsonElement>(content);

    private static string[] Strings(JsonElement body, string name) =>
        body.TryGetProperty(name, out var list)
            ? [.. list.EnumerateArray().Select(item => item.GetString()!)]
            : [];

    // A page token names the place in the list, as something that only the service understands.
    private (T[] Items, string? Next) Page<T>(IReadOnlyList<T> all, int limit)
    {
        var start = Asked("pageToken") is { } token
            ? int.Parse(token.TrimStart('p'), CultureInfo.InvariantCulture)
            : 0;
        var next = start + limit;
        return ([.. all.Skip(start).Take(limit)], next < all.Count ? $"p{next}" : null);
    }

    private HttpResponseMessage History()
    {
        var start = ulong.Parse(Asked("startHistoryId")!, CultureInfo.InvariantCulture);
        if (start < mailbox.Forgotten)
        {
            return Status(HttpStatusCode.NotFound);
        }
        if (mailbox.ForgetsPages && Asked("pageToken") != null)
        {
            return Status(HttpStatusCode.NotFound);
        }
        if (mailbox.EmptyPages > 0)
        {
            mailbox.EmptyPages--;
            return Reply(new { nextPageToken = "p0", historyId = Text(mailbox.Record) });
        }
        var (items, next) = Page([.. mailbox.Changes.Where(change => change.Id > start)], Limit(100));
        return Reply(
            new
            {
                history = items.Select(change => new Dictionary<string, object>
                {
                    ["id"] = Text(change.Id),
                    [change.Kind] = new[]
                    {
                        new
                        {
                            message = new
                            {
                                id = change.Message,
                                threadId = change.Thread,
                                labelIds = change.Present,
                            },
                            labelIds = change.Labels,
                        },
                    },
                }),
                nextPageToken = next,
                historyId = Text(mailbox.Record),
            }
        );
    }

    private HttpResponseMessage Watch()
    {
        mailbox.Topic = Json.GetProperty("topicName").GetString();
        mailbox.WatchedUntil = mailbox.Now.AddDays(7);
        return Reply(
            new
            {
                historyId = Text(mailbox.Record),
                expiration = mailbox
                    .WatchedUntil.Value.ToUnixTimeMilliseconds()
                    .ToString(CultureInfo.InvariantCulture),
            }
        );
    }

    private HttpResponseMessage Stop()
    {
        mailbox.WatchedUntil = null;
        return Status(HttpStatusCode.NoContent);
    }

    private HttpResponseMessage Messages()
    {
        if (parts.Length == 1)
        {
            return List();
        }
        if (upload && parts[1] == "send")
        {
            var (metadata, message) = Upload();
            return Sent(mailbox.Send(FakeMime.Read(message), Name(metadata, "threadId")));
        }
        if (parts[1] == "batchModify")
        {
            foreach (var id in Strings(Json, "ids").Where(id => mailbox.Find(id) != null))
            {
                Change(mailbox.Get(id));
            }
            return Status(HttpStatusCode.NoContent);
        }
        var found = mailbox.Get(parts[1]);
        switch (parts.ElementAtOrDefault(2))
        {
            case "attachments":
                var data = mailbox.Content(found, parts[3]);
                return Reply(new { size = data.Length, data = Base64UrlEncoder.Encode(data) });
            case "modify":
                Change(found);
                return Reply(new { id = found.Id });
            case "trash":
                mailbox.Change(found, ["TRASH"], []);
                return Reply(new { id = found.Id });
            case "untrash":
                mailbox.Change(found, [], ["TRASH"]);
                return Reply(new { id = found.Id });
            default:
                return Reply(Shown(found));
        }
    }

    private void Change(FakeMail mail)
    {
        var body = Json;
        mailbox.Change(mail, Strings(body, "addLabelIds"), Strings(body, "removeLabelIds"));
    }

    private static HttpResponseMessage Sent(FakeMail mail) =>
        Reply(new { id = mail.Id, threadId = mail.ThreadId });

    private HttpResponseMessage List()
    {
        var labels = query.TryGetValue("labelIds", out var ids) ? ids.ToArray() : [];
        var (items, next) = Page(
            mailbox.Search(Asked("q") ?? "", labels!, Asked("includeSpamTrash") == "true"),
            Limit(100)
        );
        return Reply(
            new
            {
                messages = items.Select(mail => new { id = mail.Id, threadId = mail.ThreadId }),
                nextPageToken = next,
                resultSizeEstimate = items.Length,
            }
        );
    }

    // A read of the headers alone holds only those that were asked for.
    private object Shown(FakeMail mail) =>
        Asked("format") == "metadata"
            ? new
            {
                id = mail.Id,
                threadId = mail.ThreadId,
                labelIds = mail.Labels.ToArray(),
                snippet = mail.Snippet,
                internalDate = mail.Arrived,
                payload = new
                {
                    headers = mail
                        .Headers.Where(header =>
                            query["metadataHeaders"].Contains(header.Name, StringComparer.OrdinalIgnoreCase)
                        )
                        .Select(header => new { name = header.Name, value = header.Value }),
                },
            }
            : new
            {
                id = mail.Id,
                threadId = mail.ThreadId,
                labelIds = mail.Labels.ToArray(),
                snippet = mail.Snippet,
                internalDate = mail.Arrived,
                payload = mailbox.Payload(mail),
            };

    private HttpResponseMessage Threads()
    {
        var mails = mailbox.Thread(parts[1]);
        if (mails.Length == 0)
        {
            return Status(HttpStatusCode.NotFound);
        }
        switch (parts.ElementAtOrDefault(2))
        {
            case "modify":
                mails.ToList().ForEach(Change);
                break;
            case "trash":
                mails.ToList().ForEach(mail => mailbox.Change(mail, ["TRASH"], []));
                break;
            case "untrash":
                mails.ToList().ForEach(mail => mailbox.Change(mail, [], ["TRASH"]));
                break;
            default:
                return Reply(new { id = parts[1], messages = mails.Select(Shown) });
        }
        return Reply(new { id = parts[1] });
    }

    private HttpResponseMessage Labels()
    {
        if (parts.Length == 1 && method == HttpMethod.Get)
        {
            return Reply(new { labels = mailbox.Labels.Select(Shown) });
        }
        var body = method == HttpMethod.Delete || content.Length == 0 ? default : Json;
        if (parts.Length == 1)
        {
            var name = body.GetProperty("name").GetString()!;
            return mailbox.Labels.Any(label => label.Name == name)
                ? Status(HttpStatusCode.Conflict)
                : Reply(Shown(Written(mailbox.AddLabel(name), body)));
        }
        var found = mailbox.Labels.SingleOrDefault(label => label.Id == parts[1])
            ?? throw new KeyNotFoundException();
        if (method == HttpMethod.Delete)
        {
            mailbox.RemoveLabel(found);
            return Status(HttpStatusCode.NoContent);
        }
        if (method == HttpMethod.Patch)
        {
            if (
                body.TryGetProperty("name", out var name)
                && mailbox.Labels.Any(label => label != found && label.Name == name.GetString())
            )
            {
                return Status(HttpStatusCode.Conflict);
            }
            Written(found, body);
        }
        return Reply(Shown(found));
    }

    private static FakeLabel Written(FakeLabel label, JsonElement body)
    {
        string? Value(JsonElement from, string name) =>
            from.TryGetProperty(name, out var value) ? value.GetString() : null;
        label.Name = Value(body, "name") ?? label.Name;
        label.InList = Value(body, "labelListVisibility") ?? label.InList;
        label.InMessages = Value(body, "messageListVisibility") ?? label.InMessages;
        if (body.TryGetProperty("color", out var color) && color.ValueKind == JsonValueKind.Object)
        {
            label.Color = (Value(color, "textColor")!, Value(color, "backgroundColor")!);
        }
        return label;
    }

    private static object Shown(FakeLabel label) =>
        new
        {
            id = label.Id,
            name = label.Name,
            type = label.System ? "system" : "user",
            labelListVisibility = label.InList,
            messageListVisibility = label.InMessages,
            color = label.Color is { } color
                ? new { textColor = color.Text, backgroundColor = color.Background }
                : null,
        };

    private HttpResponseMessage Drafts()
    {
        if (parts.Length == 1 && method == HttpMethod.Get)
        {
            var found = mailbox.Search(Asked("q") ?? "", ["DRAFT"], false).Select(mail => mail.Id).ToArray();
            var (items, next) = Page(
                [.. mailbox.Drafts.Where(draft => found.Contains(draft.Value)).Select(draft => draft.Key)],
                Limit(100)
            );
            return Reply(
                new
                {
                    drafts = items.Select(id => new { id }),
                    nextPageToken = next,
                    resultSizeEstimate = items.Length,
                }
            );
        }
        if (upload)
        {
            var (metadata, message) = Upload();
            var thread =
                metadata.TryGetProperty("message", out var about) && about.ValueKind == JsonValueKind.Object
                    ? Name(about, "threadId")
                    : null;
            var mail = FakeMime.Read(message);
            return Reply(
                Shown(
                    parts.Length == 1
                        ? mailbox.AddDraft(mail, thread)
                        : mailbox.ChangeDraft(parts[1], mail, thread),
                    full: false
                )
            );
        }
        if (parts[1] == "send")
        {
            return Sent(mailbox.SendDraft(Json.GetProperty("id").GetString()!));
        }
        if (method == HttpMethod.Delete)
        {
            mailbox.DeleteDraft(parts[1]);
            return Status(HttpStatusCode.NoContent);
        }
        return Reply(Shown(parts[1], full: true));
    }

    private object Shown(string draft, bool full)
    {
        var mail = mailbox.Get(mailbox.Drafts[draft]);
        return new
        {
            id = draft,
            message = full ? Shown(mail) : new { id = mail.Id, threadId = mail.ThreadId },
        };
    }

    private static string? Name(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var value)
            ? value.GetString()
            : null;

    // The bytes of a message alone, or after a part that says where it belongs.
    private (JsonElement Metadata, byte[] Message) Upload()
    {
        if (Asked("uploadType") == "media")
        {
            Assert.Equal("message/rfc822", type);
            return (default, content);
        }
        Assert.Equal("multipart", Asked("uploadType"));
        Assert.StartsWith("multipart/related", type, StringComparison.Ordinal);
        var body = FakeMime.Parts(Encoding.UTF8.GetString(content), type);
        Assert.Equal(2, body.Length);
        Assert.StartsWith("application/json", body[0].Header("Content-Type"), StringComparison.Ordinal);
        Assert.Equal("message/rfc822", body[1].Header("Content-Type"));
        return (JsonSerializer.Deserialize<JsonElement>(body[0].Body), Encoding.UTF8.GetBytes(body[1].Body));
    }
}
