using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// The part of Twilio that text messages use, in memory and with the JSON of its documentation. The real adapter and the
// official SDK run in front of it. A test decides how a request ends, and no request leaves the machine.
internal sealed class FakeTwilio : HttpMessageHandler
{
    public const string Account = "AC11111111111111111111111111111111";
    public const string Key = "SK22222222222222222222222222222222";
    public const string Secret = "synthetic-api-secret";
    public const string Signing = "synthetic-signing-secret";
    public const string Service = "MG33333333333333333333333333333333";
    public const string Verify = "VA44444444444444444444444444444444";
    public const string Hostname = "machine.example.test";
    public const string PasscodeOfTheProvider = "135790";

    // One message as the provider knows it.
    public sealed class Message
    {
        public required string Sid { get; init; }
        public required string From { get; init; }
        public required string To { get; init; }
        public required string Body { get; init; }
        public string Direction { get; init; } = "outbound-api";
        public string? Callback { get; init; }
        public string? ServiceSid { get; init; } = Service;
        public required DateTimeOffset CreatedUtc { get; init; }
        public Dictionary<string, string> Form { get; init; } = [];
        public string Status { get; set; } = "accepted";
        public int? Error { get; set; }
        public string? Price { get; set; }

        // The random name of the attempt, from the address of its status callback.
        public string Reference => Callback![(Callback!.LastIndexOf('/') + 1)..];
    }

    public sealed record Sent(
        string Method,
        string Path,
        IReadOnlyDictionary<string, string> Form,
        string? Authorization
    );

    // Several workers ask at the same time in some tests.
    private readonly Lock gate = new();

    public required Func<DateTimeOffset> Now { get; init; }
    public List<Message> Messages { get; } = [];
    public List<Sent> Requests { get; } = [];

    // How the next requests to send end. Without one a request is accepted.
    public Queue<Func<Message, HttpResponseMessage>> Answers { get; } = new();

    // Runs after a message was taken and before its answer arrives.
    public Func<Message, Task>? BeforeAnswer { get; set; }

    // Every request fails as if the network was gone, before it leaves.
    public bool Unreachable { get; set; }

    public Message[] Outbound
    {
        get
        {
            lock (gate)
            {
                return [.. Messages.Where(item => item.Direction == "outbound-api")];
            }
        }
    }

    public static string NewSid(string prefix = "SM") =>
        prefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    // The answer is lost. Taken says whether the message was, which only the provider knows.
    public Func<Message, HttpResponseMessage> Lost(bool taken) =>
        message =>
        {
            if (taken)
            {
                Take(message);
            }
            throw new TaskCanceledException("The request timed out.", new TimeoutException());
        };

    public static Func<Message, HttpResponseMessage> Refused(int status, int code) =>
        _ => Error(status, code);

    public static Func<Message, HttpResponseMessage> Broken(int status, string body) =>
        _ => new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "text/html") };

    // A message from a phone, as the provider lists it when its webhook did not arrive.
    public Message Arrived(string from, string to, string body)
    {
        var message = new Message
        {
            Sid = NewSid(),
            From = from,
            To = to,
            Body = body,
            Direction = "inbound",
            CreatedUtc = Now(),
            Status = "received",
        };
        Take(message);
        return message;
    }

    // The signature as the documentation describes it: the address, then every field with its value in the order of the
    // names. It is written here on its own, so that it checks the validator of the SDK.
    public static string Sign(
        string url,
        IEnumerable<KeyValuePair<string, string>> fields,
        string secret = Signing,
        bool sha256 = false
    )
    {
        var key = Encoding.UTF8.GetBytes(secret);
        var text = Encoding.UTF8.GetBytes(
            url
                + string.Concat(
                    fields
                        .OrderBy(field => field.Key, StringComparer.Ordinal)
                        .Select(field => field.Key + field.Value)
                )
        );
        return Convert.ToBase64String(sha256 ? HMACSHA256.HashData(key, text) : HMACSHA1.HashData(key, text));
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken ct
    )
    {
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
        var values = HttpUtility.ParseQueryString(body);
        var form = values.AllKeys.OfType<string>().ToDictionary(name => name, name => values[name] ?? "");
        var path = request.RequestUri!.AbsolutePath;
        lock (gate)
        {
            Requests.Add(new(request.Method.Method, path, form, request.Headers.Authorization?.ToString()));
        }
        if (Unreachable)
        {
            throw new HttpRequestException(HttpRequestError.ConnectionError, "The network is not reachable.");
        }
        return request.RequestUri.Host switch
        {
            "api.twilio.com" when path == $"/2010-04-01/Accounts/{Account}/Messages.json" => request.Method
            == HttpMethod.Post
                ? await Create(form)
                : List(HttpUtility.ParseQueryString(request.RequestUri.Query)),
            "api.twilio.com" when path.StartsWith($"/2010-04-01/Accounts/{Account}/Messages/") => Fetch(path),
            "verify.twilio.com" when path == $"/v2/Services/{Verify}/Verifications" => Start(form),
            "verify.twilio.com" when path == $"/v2/Services/{Verify}/VerificationCheck" => Check(form),
            _ => Error(404, 20404),
        };
    }

    private async Task<HttpResponseMessage> Create(Dictionary<string, string> form)
    {
        var message = new Message
        {
            Sid = NewSid(),
            From = form["From"],
            To = form["To"],
            Body = form["Body"],
            Callback = form["StatusCallback"],
            ServiceSid = form["MessagingServiceSid"],
            CreatedUtc = Now(),
            Form = form,
        };
        Func<Message, HttpResponseMessage>? answer;
        lock (gate)
        {
            Answers.TryDequeue(out answer);
        }
        if (answer != null)
        {
            return answer(message);
        }
        Take(message);
        var response = Json(HttpStatusCode.Created, Resource(message));
        if (BeforeAnswer is { } act)
        {
            await act(message);
        }
        return response;
    }

    private HttpResponseMessage List(System.Collections.Specialized.NameValueCollection query)
    {
        lock (gate)
        {
            return Json(
                HttpStatusCode.OK,
                new Dictionary<string, object?>
                {
                    ["messages"] = Messages
                        .Where(item => query["To"] == null || item.To == query["To"])
                        .Where(item => query["From"] == null || item.From == query["From"])
                        .OrderByDescending(item => item.CreatedUtc)
                        .Select(Resource)
                        .ToArray(),
                    ["page"] = 0,
                    ["page_size"] = 200,
                    ["next_page_uri"] = null,
                }
            );
        }
    }

    private HttpResponseMessage Fetch(string path)
    {
        var sid = path[(path.LastIndexOf('/') + 1)..].Replace(".json", "", StringComparison.Ordinal);
        lock (gate)
        {
            return Messages.SingleOrDefault(item => item.Sid == sid) is { } found
                ? Json(HttpStatusCode.OK, Resource(found))
                : Error(404, 20404);
        }
    }

    // The provider makes and checks the code. DayByDay never learns it from here.
    private readonly Dictionary<string, (string Sid, string Status)> verifications = [];

    private HttpResponseMessage Start(Dictionary<string, string> form)
    {
        lock (gate)
        {
            var to = form["To"];
            // A repeated request for the same phone continues the one that is open.
            var sid =
                verifications.TryGetValue(to, out var open) && open.Status == "pending"
                    ? open.Sid
                    : NewSid("VE");
            verifications[to] = (sid, "pending");
            return Json(HttpStatusCode.Created, Verification(sid, to, "pending"));
        }
    }

    private HttpResponseMessage Check(Dictionary<string, string> form)
    {
        lock (gate)
        {
            var (to, found) = verifications.SingleOrDefault(pair =>
                pair.Value.Sid == form["VerificationSid"]
            );
            if (to == null || found.Status != "pending")
            {
                return Error(404, 20404);
            }
            var status = form["Code"] == PasscodeOfTheProvider ? "approved" : "pending";
            verifications[to] = (found.Sid, status);
            return Json(HttpStatusCode.Created, Verification(found.Sid, to, status));
        }
    }

    private void Take(Message message)
    {
        lock (gate)
        {
            Messages.Add(message);
        }
    }

    private static Dictionary<string, object?> Resource(Message message) =>
        new()
        {
            ["account_sid"] = Account,
            ["api_version"] = "2010-04-01",
            ["body"] = message.Body,
            ["date_created"] = message.CreatedUtc.ToString("r"),
            ["date_sent"] = message.CreatedUtc.ToString("r"),
            ["date_updated"] = message.CreatedUtc.ToString("r"),
            ["direction"] = message.Direction,
            ["error_code"] = message.Error,
            ["error_message"] = null,
            ["from"] = message.From,
            ["messaging_service_sid"] = message.ServiceSid,
            ["num_media"] = "0",
            ["num_segments"] = message.Status == "accepted" ? "0" : "1",
            ["price"] = message.Price,
            ["price_unit"] = "USD",
            ["sid"] = message.Sid,
            ["status"] = message.Status,
            ["to"] = message.To,
            ["uri"] = $"/2010-04-01/Accounts/{Account}/Messages/{message.Sid}.json",
        };

    private static Dictionary<string, object?> Verification(string sid, string to, string status) =>
        new()
        {
            ["sid"] = sid,
            ["service_sid"] = Verify,
            ["account_sid"] = Account,
            ["to"] = to,
            ["channel"] = "sms",
            ["status"] = status,
            ["valid"] = status == "approved",
        };

    private static HttpResponseMessage Error(int status, int code) =>
        Json(
            (HttpStatusCode)status,
            new Dictionary<string, object?>
            {
                ["code"] = code,
                ["message"] = "A synthetic error that names +16045550299.",
                ["more_info"] = $"https://www.twilio.com/docs/errors/{code}",
                ["status"] = status,
            }
        );

    private static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
}
