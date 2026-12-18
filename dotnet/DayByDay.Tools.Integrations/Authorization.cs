using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Tools.Integrations;

internal enum AccountProvider
{
    Google,
    OneDrive,
    OneDriveRead,
    ChatGpt,
}

internal sealed class Grant
{
    public required string Access { get; init; }
    public required string Client { get; init; }
    public required string[] Scopes { get; init; }
    public required DateTimeOffset ExpiresUtc { get; init; }
    public string? Refresh { get; init; }
    public string? Subject { get; init; }
    public bool PlanEnabled =>
        Subject != null && Scopes.Contains("chatgpt.tokens.use.direct") && Scopes.Contains("resource.invoke");
}

internal sealed class Authorization(AccountProvider provider, string clientId, TimeProvider clock)
{
    private const string Resource = "https://api.openai.com/v1";
    internal const string Issuer = "https://auth.openai.com";
    internal const string Dynamic = "dynamic_agent_client";
    internal const string GoogleScopes =
        "https://www.googleapis.com/auth/calendar.calendarlist.readonly https://www.googleapis.com/auth/calendar.events.readonly";
    internal const string OneDriveScope = "Files.ReadWrite";
    private const string ChatScopes =
        "openid profile email offline_access resource.invoke chatgpt.tokens.use.direct";
    private const string Microsoft = "https://login.microsoftonline.com/consumers/oauth2/v2.0/";

    private static string Random() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private readonly string state = Random();
    private readonly string nonce = Random();
    private readonly string verifier = Random();
    private readonly DateTimeOffset expires = clock.GetUtcNow().AddMinutes(4);
    private int consumed;

    private string Scope =>
        provider switch
        {
            AccountProvider.Google => GoogleScopes,
            AccountProvider.OneDrive => OneDriveScope,
            AccountProvider.OneDriveRead => "Files.Read",
            _ => ChatScopes,
        };

    internal string Callback =>
        provider switch
        {
            AccountProvider.Google => "http://127.0.0.1:1461/",
            AccountProvider.OneDrive or AccountProvider.OneDriveRead =>
                "http://127.0.0.1:1462/onedrive/callback",
            _ => "http://127.0.0.1:1455/auth/callback",
        };

    internal Uri Start(Guid hostId)
    {
        var endpoint = provider switch
        {
            AccountProvider.Google => "https://accounts.google.com/o/oauth2/v2/auth",
            AccountProvider.OneDrive or AccountProvider.OneDriveRead => Microsoft + "authorize",
            _ => Issuer + "/api/accounts/authorize",
        };
        var query = HttpUtility.ParseQueryString("");
        query["client_id"] = clientId;
        query["scope"] = Scope;
        query["response_type"] = "code";
        query["redirect_uri"] = Callback;
        query["state"] = state;
        query["code_challenge_method"] = "S256";
        query["code_challenge"] = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        if (provider == AccountProvider.ChatGpt)
        {
            if (hostId == Guid.Empty)
            {
                throw new ProviderError("invalid_host_id");
            }

            query["ext_agent_host_id"] = $"urn:uuid:{hostId:D}";
            query["nonce"] = nonce;
            query["resource"] = Resource;
            if (clientId == Dynamic)
            {
                query["agent_name_hint"] = "DayByDay";
            }
        }
        return new UriBuilder(endpoint) { Query = query.ToString() }.Uri;
    }

    internal (string Code, string Client) Validate(string callback)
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

        var client = query["client_id"] ?? clientId;
        if (
            string.IsNullOrWhiteSpace(client)
            || client == Dynamic
            || client.Length > 512
            || (client != clientId && (clientId != Dynamic || provider != AccountProvider.ChatGpt))
            || string.IsNullOrWhiteSpace(query["code"])
        )
        {
            throw new ProviderError("invalid_grant");
        }

        return (query["code"]!, client);
    }

    public async Task<Grant> LoginAsync(
        HttpClient http,
        Guid hostId,
        string? googleSecret,
        string? previousSubject,
        CancellationToken ct
    )
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var (code, client) = await ReceiveAsync(hostId, OpenBrowser, timeout.Token);
        var url = provider switch
        {
            AccountProvider.Google => "https://oauth2.googleapis.com/token",
            AccountProvider.OneDrive or AccountProvider.OneDriveRead => Microsoft + "token",
            _ => Issuer + "/api/accounts/oauth/token",
        };
        var form = new Dictionary<string, string>
        {
            ["code"] = code,
            ["client_id"] = client,
            ["code_verifier"] = verifier,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = Callback,
        };
        if (provider == AccountProvider.ChatGpt)
        {
            form["resource"] = Resource;
        }

        if (provider == AccountProvider.Google && !string.IsNullOrEmpty(googleSecret))
        {
            form["client_secret"] = googleSecret;
        }

        var requestedUtc = clock.GetUtcNow();
        var tokens = await ProviderHttp.JsonAsync(
            http,
            new(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) },
            ct
        );
        var scope = tokens.Required("scope").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (
            !tokens.Required("token_type").Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || tokens.GetProperty("expires_in").GetInt32() < 1
            || (
                provider != AccountProvider.ChatGpt
                && Scope.Split(' ').Except(scope, StringComparer.OrdinalIgnoreCase).Any()
            )
        )
        {
            throw new ProviderError("scope_missing");
        }

        string? subject = null;
        if (provider == AccountProvider.ChatGpt)
        {
            var keys = await ProviderHttp.JsonAsync(
                http,
                new(HttpMethod.Get, await DiscoverAsync(http, "jwks_uri", ct)),
                ct
            );
            subject = await VerifyIdentityAsync(
                tokens.Required("id_token"),
                client,
                new JsonWebKeySet(keys.GetRawText()).GetSigningKeys()
            );
            if (previousSubject != null && subject != previousSubject)
            {
                throw new ProviderError("wrong_account");
            }
        }
        return new Grant
        {
            Access = tokens.Required("access_token"),
            Client = client,
            Subject = subject,
            ExpiresUtc = requestedUtc.AddSeconds(tokens.GetProperty("expires_in").GetInt32()),
            Refresh = tokens.Optional("refresh_token"),
            Scopes = scope,
        };
    }

    private static async Task<Uri> DiscoverAsync(HttpClient http, string key, CancellationToken ct)
    {
        var config = await ProviderHttp.JsonAsync(
            http,
            new(HttpMethod.Get, Issuer + "/.well-known/openid-configuration"),
            ct
        );
        var uri = new Uri(config.Required(key));
        if (
            config.Required("issuer") != Issuer
            || uri.Scheme != "https"
            || !uri.IsDefaultPort
            || uri.IdnHost != "auth.openai.com"
            || uri.UserInfo != ""
            || uri.Fragment != ""
        )
        {
            throw new ProviderError("invalid_issuer");
        }

        return uri;
    }

    internal async Task<string> VerifyIdentityAsync(
        string token,
        string client,
        IEnumerable<SecurityKey> keys
    )
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(
            token,
            new TokenValidationParameters
            {
                IssuerSigningKeys = keys,
                ValidateIssuerSigningKey = true,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ValidIssuer = Issuer,
                ValidAudience = client,
                IgnoreTrailingSlashWhenValidatingAudience = false,
                ClockSkew = TimeSpan.FromSeconds(30),
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                RequireSignedTokens = true,
                RequireExpirationTime = true,
            }
        );
        if (
            !result.IsValid
            || result.SecurityToken is not JsonWebToken jwt
            || jwt.Subject is not { Length: > 0 and <= 512 }
            || jwt.GetPayloadValue<string>("nonce") != nonce
            || !jwt.Audiences.SequenceEqual([client])
            || (jwt.TryGetPayloadValue<string>("azp", out var azp) && azp != client)
        )
        {
            throw new ProviderError("invalid_identity");
        }

        return jwt.Subject;
    }

    internal static async Task RevokeAsync(HttpClient http, Grant grant, CancellationToken ct)
    {
        if (grant.Refresh == null)
        {
            return;
        }

        var target = await DiscoverAsync(http, "revocation_endpoint", ct);
        using var response = await http.PostAsync(
            target,
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["token"] = grant.Refresh,
                    ["token_type_hint"] = "refresh_token",
                    ["client_id"] = grant.Client,
                }
            ),
            ct
        );
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new ProviderError("revocation_unconfirmed");
        }
    }

    // Only one loopback GET, without logging query parameters or accepting a forwarded host.
    internal async Task<(string Code, string Client)> ReceiveAsync(
        Guid hostId,
        Action<Uri> open,
        CancellationToken ct
    )
    {
        var redirect = new Uri(Callback);
        using var listener = new TcpListener(IPAddress.Loopback, redirect.Port);
        listener.Start(1);
        open(Start(hostId));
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
