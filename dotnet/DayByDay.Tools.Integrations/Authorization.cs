using System.Buffers.Text;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Web;

namespace DayByDay.Tools.Integrations;

internal sealed class Grant
{
    public required string Access { get; init; }
    public required string Client { get; init; }
    public required string[] Scopes { get; init; }
    public required DateTimeOffset ExpiresUtc { get; init; }
    public string? Refresh { get; init; }
}

// One Google sign-in for the read-only calendar experiment: a loopback callback, PKCE and a state value that works once.
internal sealed class Authorization(string clientId, TimeProvider clock)
{
    internal const string GoogleScopes =
        "https://www.googleapis.com/auth/calendar.calendarlist.readonly https://www.googleapis.com/auth/calendar.events.readonly";

    private static string Random() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private readonly string state = Random();
    private readonly string verifier = Random();
    private readonly DateTimeOffset expires = clock.GetUtcNow().AddMinutes(4);
    private int consumed;

    internal string Callback => "http://127.0.0.1:1461/";

    internal Uri Start()
    {
        var query = HttpUtility.ParseQueryString("");
        query["client_id"] = clientId;
        query["scope"] = GoogleScopes;
        query["response_type"] = "code";
        query["redirect_uri"] = Callback;
        query["state"] = state;
        query["code_challenge_method"] = "S256";
        query["code_challenge"] = Base64Url.EncodeToString(
            SHA256.HashData(Encoding.ASCII.GetBytes(verifier))
        );
        return new UriBuilder("https://accounts.google.com/o/oauth2/v2/auth")
        {
            Query = query.ToString(),
        }.Uri;
    }

    internal string Validate(string callback)
    {
        if (
            !callback.StartsWith(Callback + "?", StringComparison.Ordinal)
            || callback.Length > 8192
            || callback.Contains('#')
            || expires <= clock.GetUtcNow()
        )
        {
            throw new ProviderError("invalid_callback");
        }

        var query = HttpUtility.ParseQueryString(callback[(Callback.Length + 1)..]);
        if (
            query["state"] != state
            || query.AllKeys.Any(k => k == null || query.GetValues(k)?.Length != 1)
            || Interlocked.Exchange(ref consumed, 1) != 0
        )
        {
            throw new ProviderError("invalid_callback");
        }

        if (query["error"] != null)
        {
            throw new ProviderError("consent_denied");
        }

        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(query["code"]))
        {
            throw new ProviderError("invalid_grant");
        }

        return query["code"]!;
    }

    public async Task<Grant> LoginAsync(HttpClient http, string? googleSecret, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var code = await ReceiveAsync(OpenBrowser, timeout.Token);
        var form = new Dictionary<string, string>
        {
            ["code"] = code,
            ["client_id"] = clientId,
            ["code_verifier"] = verifier,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = Callback,
        };
        if (!string.IsNullOrEmpty(googleSecret))
        {
            form["client_secret"] = googleSecret;
        }

        var requestedUtc = clock.GetUtcNow();
        var tokens = await ProviderHttp.JsonAsync(
            http,
            new(HttpMethod.Post, "https://oauth2.googleapis.com/token")
            {
                Content = new FormUrlEncodedContent(form),
            },
            ct
        );
        var scope = tokens.Required("scope").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (
            !tokens.Required("token_type").Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || tokens.GetProperty("expires_in").GetInt32() < 1
            || GoogleScopes.Split(' ').Except(scope, StringComparer.OrdinalIgnoreCase).Any()
        )
        {
            throw new ProviderError("scope_missing");
        }

        return new Grant
        {
            Access = tokens.Required("access_token"),
            Client = clientId,
            ExpiresUtc = requestedUtc.AddSeconds(tokens.GetProperty("expires_in").GetInt32()),
            Refresh = tokens.Optional("refresh_token"),
            Scopes = scope,
        };
    }

    // Only one loopback GET, without logging query parameters or accepting a forwarded host.
    internal async Task<string> ReceiveAsync(Action<Uri> open, CancellationToken ct)
    {
        var redirect = new Uri(Callback);
        using var listener = new TcpListener(IPAddress.Loopback, redirect.Port);
        listener.Start(1);
        open(Start());
        using var browser = await listener.AcceptTcpClientAsync(ct);
        await using var socket = browser.GetStream();
        var bytes = new byte[16384];
        int used = 0;
        while (bytes.AsSpan(0, used).IndexOf("\r\n\r\n"u8) < 0)
        {
            int count = await socket.ReadAsync(bytes.AsMemory(used), ct);
            if (count == 0)
            {
                throw new ProviderError("invalid_callback");
            }

            used += count;
        }
        var lines = Encoding.ASCII.GetString(bytes, 0, used).Split("\r\n");
        var request = lines[0].Split(' ');
        if (
            request is not ["GET", _, "HTTP/1.1"]
            || !lines
                .Where(s => s.StartsWith("host:", StringComparison.OrdinalIgnoreCase))
                .Select(s => s[5..].Trim())
                .SequenceEqual([redirect.Authority])
        )
        {
            throw new ProviderError("invalid_callback");
        }

        var result = Validate(redirect.GetLeftPart(UriPartial.Authority) + request[1]);
        await socket.WriteAsync(
            Encoding.ASCII.GetBytes(
                "HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\n"
                    + "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'\r\n"
                    + "Connection: close\r\n\r\nReturn to the DayByDay terminal to check the result."
            ),
            ct
        );
        return result;
    }

    private static void OpenBrowser(Uri uri)
    {
        using var process = Process.Start(
            new ProcessStartInfo
            {
                UseShellExecute = false,
                FileName = OperatingSystem.IsMacOS() ? "/usr/bin/open" : "/usr/bin/xdg-open",
                ArgumentList = { uri.AbsoluteUri },
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            }
        ) ?? throw new ProviderError("browser_unavailable");
    }
}
