using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Assistant.Business.OpenAi.Inference;
using DayByDay.Assistant.Business.OpenAi.Storage;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using static DayByDay.Assistant.Business.OpenAi.Inference.OpenAiApi;

namespace DayByDay.Assistant.Business.OpenAi.ChatGpt;

// Sign in with ChatGPT for a local app: dynamic registration, PKCE, a loopback callback and
// rotating refresh tokens. Only one attempt is active. Tokens never leave the host.
internal sealed class ChatGptAccount(
    PrivateFile store,
    TimeProvider clock,
    HttpClient http,
    ChatGptCallback callback
) : IDisposable
{
    internal const string Issuer = "https://auth.openai.com";
    internal const string AuthorizeUrl = Issuer + "/api/accounts/authorize";
    internal const string TokenUrl = Issuer + "/api/accounts/oauth/token";
    internal const string Resource = OpenAiApi.Base;
    internal const string Dynamic = "dynamic_agent_client";
    internal const string PlanScope = "chatgpt.tokens.use.direct";
    internal const string Workspace = "https://localhost:7443/#/settings/openai";
    private const string Scopes = "openid profile email offline_access resource.invoke " + PlanScope;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);
    private static readonly string[] Terminal =
    [
        "invalid_grant",
        "invalid_refresh_token",
        "token_expired",
        "refresh_token_expired",
        "refresh_token_invalidated",
        "refresh_token_reused",
    ];
    private static readonly JsonDocumentOptions Strict = new()
    {
        MaxDepth = 16,
        AllowDuplicateProperties = false,
    };

    private readonly SemaphoreSlim renewal = new(1, 1);
    private readonly SemaphoreSlim discovery = new(1, 1);
    private readonly Lock gate = new();
    private Attempt? pending;
    private string signIn = "idle";
    private string? failure;
    private IList<SecurityKey>? keys;
    private DateTimeOffset keysExpire;

    private sealed class Attempt(string client, TcpListener listener, CancellationTokenSource expiry)
    {
        public string Client { get; } = client;
        public TcpListener Listener { get; } = listener;
        public CancellationTokenSource Expiry { get; } = expiry;
        public string State { get; } = RandomToken();
        public string Nonce { get; } = RandomToken();
        public string Verifier { get; } = RandomToken();
        public int Consumed;
    }

    private sealed record Tokens(
        string Access,
        DateTimeOffset AccessExpires,
        string? Refresh,
        DateTimeOffset? Earliest,
        string[] Scopes,
        string? IdToken
    );

    public ChatGptStatusDto Status()
    {
        var now = clock.GetUtcNow();
        ChatGptProfile? profile;
        try
        {
            profile = store.Read<ChatGptProfile>(ChatGptProfile.FileName);
        }
        catch (ApiErrorException)
        {
            // An unreadable provider file must not prevent opening Settings.
            return new ChatGptStatusDto(false, false, null, null, null, "failed", "storage", null);
        }
        string state;
        string? reason;
        lock (gate)
        {
            state = signIn;
            reason = failure;
        }
        var connected = profile?.Connected(now) == true;
        return new ChatGptStatusDto(
            connected,
            connected && profile!.PlanEnabled,
            connected ? profile!.Email : null,
            profile?.Model,
            profile?.Effort,
            state,
            reason,
            connected ? profile!.RefreshExpiresUtc : null
        );
    }

    public string Begin()
    {
        if (!store.Available)
        {
            throw new ApiErrorException("openai_storage_unavailable", 503);
        }
        var profile = store.Read<ChatGptProfile>(ChatGptProfile.FileName);
        if (profile == null)
        {
            profile = new ChatGptProfile { HostId = Guid.NewGuid() };
            store.Write(ChatGptProfile.FileName, profile);
        }

        Attempt attempt;
        lock (gate)
        {
            Stop(pending);
            var listener = new TcpListener(IPAddress.Parse(callback.Address), callback.Port);
            try
            {
                listener.Start(8);
            }
            catch (SocketException)
            {
                listener.Dispose();
                signIn = "failed";
                failure = "callback_unavailable";
                throw new ApiErrorException("chatgpt_callback_unavailable", 503);
            }
            attempt = new Attempt(
                profile.ClientId ?? Dynamic,
                listener,
                new CancellationTokenSource(Lifetime, clock)
            );
            pending = attempt;
            signIn = "pending";
            failure = null;
        }
        _ = Task.Run(() => Listen(attempt));

        var query = new Dictionary<string, string?>
        {
            ["client_id"] = attempt.Client,
            ["response_type"] = "code",
            ["redirect_uri"] = callback.Redirect,
            ["scope"] = Scopes,
            ["resource"] = Resource,
            ["state"] = attempt.State,
            ["nonce"] = attempt.Nonce,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = Base64UrlEncoder.Encode(
                SHA256.HashData(Encoding.ASCII.GetBytes(attempt.Verifier))
            ),
            ["ext_agent_host_id"] = $"urn:uuid:{profile.HostId:D}",
        };
        if (attempt.Client == Dynamic)
        {
            query["agent_name_hint"] = "DayByDay";
        }
        return QueryHelpers.AddQueryString(AuthorizeUrl, query);
    }

    public async Task<string> AccessToken(CancellationToken ct)
    {
        await renewal.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            var profile = store.Read<ChatGptProfile>(ChatGptProfile.FileName);
            if (profile?.Connected(now) != true)
            {
                throw new ApiErrorException("chatgpt_disconnected");
            }
            if (!profile.PlanEnabled)
            {
                throw new ApiErrorException("chatgpt_plan_disabled");
            }
            if (profile.AccessToken != null && profile.AccessExpiresUtc > now.AddMinutes(1))
            {
                return profile.AccessToken;
            }
            if (profile.EarliestRefreshUtc > now)
            {
                return profile.AccessToken != null && profile.AccessExpiresUtc > now.AddSeconds(1)
                    ? profile.AccessToken
                    : throw new ApiErrorException("chatgpt_busy", 503);
            }

            var renewed = await Refresh(profile, ct);
            store.Write(ChatGptProfile.FileName, renewed);
            return renewed.AccessToken!;
        }
        finally
        {
            renewal.Release();
        }
    }

    // Revoke the refresh token when possible. Local tokens are removed either way.
    public async Task<bool> Disconnect(CancellationToken ct)
    {
        lock (gate)
        {
            Stop(pending);
            signIn = "idle";
            failure = null;
        }
        await renewal.WaitAsync(ct);
        try
        {
            var profile = store.Read<ChatGptProfile>(ChatGptProfile.FileName);
            if (profile?.RefreshToken == null)
            {
                if (profile != null)
                {
                    store.Write(ChatGptProfile.FileName, profile.WithoutTokens());
                }
                return true;
            }
            var revoked = false;
            try
            {
                var endpoint = await Discover("revocation_endpoint", ct);
                using var form = new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["token"] = profile.RefreshToken,
                        ["token_type_hint"] = "refresh_token",
                        ["client_id"] = profile.ClientId!,
                    }
                );
                using var response = await http.PostAsync(endpoint, form, ct);
                revoked = response.StatusCode == HttpStatusCode.OK;
            }
            catch (Exception error) when (error is HttpRequestException or ApiErrorException or JsonException)
            {
                // Removing local access still stops DayByDay from using the plan.
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // A provider timeout must not keep a credential the owner asked to remove.
            }
            store.Write(ChatGptProfile.FileName, profile.WithoutTokens());
            return revoked;
        }
        finally
        {
            renewal.Release();
        }
    }

    public ChatGptProfile Profile() =>
        store.Read<ChatGptProfile>(ChatGptProfile.FileName) is { } profile
        && profile.Connected(clock.GetUtcNow())
            ? profile
            : throw new ApiErrorException("chatgpt_disconnected");

    public void Save(ChatGptProfile profile) => store.Write(ChatGptProfile.FileName, profile);

    private async Task Listen(Attempt attempt)
    {
        var ct = attempt.Expiry.Token;
        try
        {
            while (!ct.IsCancellationRequested && Volatile.Read(ref attempt.Consumed) == 0)
            {
                var connection = await attempt.Listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => Serve(attempt, connection));
            }
        }
        catch (Exception error)
            when (error is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            lock (gate)
            {
                if (pending == attempt && Volatile.Read(ref attempt.Consumed) == 0)
                {
                    signIn = "failed";
                    failure = "expired";
                    Stop(attempt);
                }
            }
        }
    }

    // Only one loopback GET completes the attempt. Never log the query or accept a forwarded host.
    private async Task Serve(Attempt attempt, TcpClient connection)
    {
        using var client = connection;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(attempt.Expiry.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await using var stream = client.GetStream();
            var target = await ReadTarget(stream, timeout.Token);
            if (target == null)
            {
                await Reply(stream, "400 Bad Request", null, timeout.Token);
                return;
            }
            var path = target.Split('?', 2)[0];
            if (path != "/auth/callback" || !target.StartsWith("/auth/callback?", StringComparison.Ordinal))
            {
                await Reply(stream, "404 Not Found", null, timeout.Token);
                return;
            }
            var query = QueryHelpers.ParseQuery(target[(path.Length + 1)..]);
            if (
                query.Any(pair => pair.Value.Count != 1)
                || query["state"].ToString() is not { Length: 43 } state
                || !CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(state),
                    Encoding.ASCII.GetBytes(attempt.State)
                )
                || Interlocked.Exchange(ref attempt.Consumed, 1) != 0
            )
            {
                await Reply(stream, "400 Bad Request", null, timeout.Token);
                return;
            }

            var result = "failed";
            try
            {
                await Complete(attempt, query, attempt.Expiry.Token);
                result = "connected";
            }
            catch (ApiErrorException error)
            {
                Fail(
                    attempt,
                    error.Message switch
                    {
                        "openai_storage_unavailable" => "storage",
                        var code when code.StartsWith("chatgpt_", StringComparison.Ordinal) => code[8..],
                        _ => "invalid_grant",
                    }
                );
            }
            catch (Exception error)
                when (error is HttpRequestException or JsonException or OperationCanceledException)
            {
                Fail(attempt, "exchange_failed");
            }
            finally
            {
                lock (gate)
                {
                    if (pending == attempt)
                    {
                        if (result == "connected")
                        {
                            signIn = "idle";
                        }
                        Stop(attempt);
                    }
                }
            }
            await Reply(stream, "302 Found", Workspace, CancellationToken.None);
        }
        catch (Exception error)
            when (error
                    is IOException
                        or SocketException
                        or OperationCanceledException
                        or ObjectDisposedException
            )
        {
            // An idle or broken browser connection cannot complete the attempt.
        }
    }

    private void Fail(Attempt attempt, string reason)
    {
        lock (gate)
        {
            if (pending == attempt)
            {
                signIn = "failed";
                failure = reason;
            }
        }
    }

    private async Task Complete(
        Attempt attempt,
        Dictionary<string, Microsoft.Extensions.Primitives.StringValues> query,
        CancellationToken ct
    )
    {
        if (query.ContainsKey("error"))
        {
            throw new ApiErrorException("chatgpt_consent_denied");
        }
        var client = query.TryGetValue("client_id", out var issued) ? issued.ToString() : attempt.Client;
        var code = query.TryGetValue("code", out var value) ? value.ToString() : "";
        if (
            client is not { Length: > 0 and <= 512 }
            || client == Dynamic
            || client.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.'))
            || attempt.Client != Dynamic && client != attempt.Client
            || code is not { Length: > 0 and <= 4096 }
        )
        {
            throw new ApiErrorException("chatgpt_invalid_grant");
        }

        using var form = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = client,
                ["code"] = code,
                ["code_verifier"] = attempt.Verifier,
                ["redirect_uri"] = callback.Redirect,
                ["resource"] = Resource,
            }
        );
        using var response = await http.PostAsync(TokenUrl, form, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new ApiErrorException("chatgpt_invalid_grant");
        }
        var tokens = ReadTokens(await ReadJson(response, ct), requireRefresh: true);
        var identity = await Verify(
            tokens.IdToken ?? throw new ApiErrorException("chatgpt_invalid_identity"),
            client,
            attempt.Nonce,
            ct
        );
        var now = clock.GetUtcNow();
        lock (gate)
        {
            if (pending != attempt || ct.IsCancellationRequested)
            {
                throw new ApiErrorException("chatgpt_expired");
            }
            var previous = store.Read<ChatGptProfile>(ChatGptProfile.FileName)
                ?? throw new ApiErrorException("chatgpt_unavailable", 503);
            var sameAccount = previous.Subject == null || previous.Subject == identity.Subject;
            store.Write(
                ChatGptProfile.FileName,
                previous with
                {
                    ClientId = client,
                    Subject = identity.Subject,
                    Email = identity.Email,
                    Scopes = tokens.Scopes,
                    AccessToken = tokens.Access,
                    AccessExpiresUtc = tokens.AccessExpires,
                    RefreshToken = tokens.Refresh,
                    RefreshExpiresUtc = now.Add(RefreshLifetime),
                    EarliestRefreshUtc = tokens.Earliest,
                    // A different account has its own catalogue. Ask the owner to choose again.
                    Model = sameAccount ? previous.Model : null,
                    Effort = sameAccount ? previous.Effort : null,
                }
            );
            failure = tokens.Scopes.Contains(PlanScope) ? null : "plan_disabled";
        }
    }

    private async Task<ChatGptProfile> Refresh(ChatGptProfile profile, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            using var form = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["client_id"] = profile.ClientId!,
                    ["refresh_token"] = profile.RefreshToken!,
                    ["resource"] = Resource,
                }
            );
            response = await http.PostAsync(TokenUrl, form, ct);
        }
        catch (Exception error)
            when (error is HttpRequestException
                || error is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            // Keep the saved connection after a temporary network failure.
            throw new ApiErrorException("chatgpt_unavailable", 503);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var code = await ErrorCode(response, ct);
                if (Terminal.Contains(code))
                {
                    store.Write(ChatGptProfile.FileName, profile.WithoutTokens());
                    throw new ApiErrorException("chatgpt_reconnect", 503);
                }
                throw code == "invalid_client"
                    ? new ApiErrorException("chatgpt_reconnect", 503)
                    : new ApiErrorException("chatgpt_unavailable", 503);
            }

            Tokens tokens;
            try
            {
                tokens = ReadTokens(await ReadJson(response, ct), requireRefresh: false);
            }
            catch (JsonException)
            {
                throw new ApiErrorException("chatgpt_unavailable", 503);
            }
            if (tokens.IdToken != null)
            {
                var identity = await Verify(tokens.IdToken, profile.ClientId!, null, ct);
                if (identity.Subject != profile.Subject)
                {
                    store.Write(ChatGptProfile.FileName, profile.WithoutTokens());
                    throw new ApiErrorException("chatgpt_reconnect", 503);
                }
            }
            var now = clock.GetUtcNow();
            return profile with
            {
                Scopes = tokens.Scopes.Length == 0 ? profile.Scopes : tokens.Scopes,
                AccessToken = tokens.Access,
                AccessExpiresUtc = tokens.AccessExpires,
                RefreshToken = tokens.Refresh ?? profile.RefreshToken,
                RefreshExpiresUtc =
                    tokens.Refresh == null ? profile.RefreshExpiresUtc : now.Add(RefreshLifetime),
                EarliestRefreshUtc = tokens.Earliest,
            };
        }
    }

    private Tokens ReadTokens(JsonElement data, bool requireRefresh)
    {
        var now = clock.GetUtcNow();
        var access = Text(data, "access_token");
        var refresh = Text(data, "refresh_token");
        var scope = Text(data, "scope");
        if (
            access is not { Length: > 0 and <= 16384 }
            || !string.Equals(Text(data, "token_type"), "Bearer", StringComparison.OrdinalIgnoreCase)
            || !data.TryGetProperty("expires_in", out var seconds)
            || seconds.ValueKind != JsonValueKind.Number
            || !seconds.TryGetInt32(out var lifetime)
            || lifetime is < 1 or > 86400
            || refresh is { Length: 0 or > 16384 }
            || requireRefresh && refresh == null
        )
        {
            throw new ApiErrorException("chatgpt_invalid_grant");
        }
        DateTimeOffset? earliest = null;
        if (data.TryGetProperty("earliest_refresh_at", out var at))
        {
            if (at.ValueKind == JsonValueKind.Number && at.TryGetInt64(out var epoch) && epoch > 0)
            {
                earliest =
                    epoch > 1_000_000_000_000
                        ? DateTimeOffset.FromUnixTimeMilliseconds(epoch)
                        : DateTimeOffset.FromUnixTimeSeconds(epoch);
            }
            else if (
                at.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(at.GetString(), out var parsed)
            )
            {
                earliest = parsed.ToUniversalTime();
            }
            // Never wait more than one access lifetime for a renewal window.
            if (earliest > now.AddSeconds(lifetime))
            {
                earliest = now.AddSeconds(lifetime);
            }
        }
        return new Tokens(
            access,
            now.AddSeconds(lifetime),
            refresh,
            earliest,
            scope?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [],
            Text(data, "id_token")
        );
    }

    private async Task<(string Subject, string? Email)> Verify(
        string token,
        string client,
        string? nonce,
        CancellationToken ct
    )
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(
            token,
            new TokenValidationParameters
            {
                IssuerSigningKeys = await SigningKeys(ct),
                ValidateIssuerSigningKey = true,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ValidIssuer = Issuer,
                ValidAudience = client,
                IgnoreTrailingSlashWhenValidatingAudience = false,
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                RequireSignedTokens = true,
                RequireExpirationTime = true,
                LifetimeValidator = (notBefore, expires, _, _) =>
                    expires > clock.GetUtcNow().UtcDateTime.AddSeconds(-30)
                    && (notBefore == null || notBefore < clock.GetUtcNow().UtcDateTime.AddSeconds(30)),
            }
        );
        if (
            !result.IsValid
            || result.SecurityToken is not JsonWebToken jwt
            || jwt.Subject is not { Length: > 0 and <= 512 }
            || !jwt.Audiences.SequenceEqual([client])
            || jwt.TryGetPayloadValue<string>("azp", out var azp) && azp != client
            || nonce != null && (!jwt.TryGetPayloadValue<string>("nonce", out var actual) || actual != nonce)
        )
        {
            throw new ApiErrorException("chatgpt_invalid_identity");
        }
        var email =
            jwt.TryGetPayloadValue<string>("email", out var address) && address is { Length: > 3 and <= 320 }
                ? address
                : null;
        return (jwt.Subject, email);
    }

    private async Task<IList<SecurityKey>> SigningKeys(CancellationToken ct)
    {
        await discovery.WaitAsync(ct);
        try
        {
            if (keys != null && keysExpire > clock.GetUtcNow())
            {
                return keys;
            }
        }
        finally
        {
            discovery.Release();
        }
        var location = await Discover("jwks_uri", ct);
        using var response = await http.GetAsync(location, ct);
        response.EnsureSuccessStatusCode();
        var set = new JsonWebKeySet(await response.Content.ReadAsStringAsync(ct)).GetSigningKeys();
        await discovery.WaitAsync(ct);
        try
        {
            keys = set;
            keysExpire = clock.GetUtcNow().AddMinutes(10);
            return set;
        }
        finally
        {
            discovery.Release();
        }
    }

    // Trust only HTTPS endpoints that the fixed issuer publishes on its own host.
    private async Task<Uri> Discover(string key, CancellationToken ct)
    {
        using var response = await http.GetAsync(Issuer + "/.well-known/openid-configuration", ct);
        response.EnsureSuccessStatusCode();
        var config = await ReadJson(response, ct);
        if (
            Text(config, "issuer") != Issuer
            || !Uri.TryCreate(Text(config, key), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort
            || uri.IdnHost != "auth.openai.com"
            || uri.UserInfo.Length != 0
            || uri.Fragment.Length != 0
        )
        {
            throw new ApiErrorException("chatgpt_invalid_identity");
        }
        return uri;
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response, CancellationToken ct)
    {
        if (
            response.Content.Headers.ContentType?.MediaType
            is not ("application/json" or "application/jwk-set+json")
        )
        {
            throw new JsonException("Unexpected content type.");
        }
        return JsonElement.Parse(await response.Content.ReadAsByteArrayAsync(ct), Strict);
    }

    private static async Task<string?> ErrorCode(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var data = await ReadJson(response, ct);
            if (!data.TryGetProperty("error", out var error))
            {
                return null;
            }
            return error.ValueKind switch
            {
                JsonValueKind.String => error.GetString(),
                JsonValueKind.Object => Text(error, "code"),
                _ => null,
            };
        }
        catch (Exception error) when (error is JsonException or HttpRequestException)
        {
            return null;
        }
    }

    // Read one request head without following a forwarded host or reusing the connection.
    private async Task<string?> ReadTarget(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[16384];
        var used = 0;
        while (buffer.AsSpan(0, used).IndexOf("\r\n\r\n"u8) < 0)
        {
            if (used == buffer.Length)
            {
                return null;
            }
            var count = await stream.ReadAsync(buffer.AsMemory(used), ct);
            if (count == 0)
            {
                return null;
            }
            used += count;
        }
        var lines = Encoding.ASCII.GetString(buffer, 0, used).Split("\r\n");
        var request = lines[0].Split(' ');
        var hosts = lines
            .Skip(1)
            .Where(line => line.StartsWith("host:", StringComparison.OrdinalIgnoreCase))
            .Select(line => line[5..].Trim())
            .ToArray();
        return
            request is ["GET", var target, "HTTP/1.1"]
            && hosts is [var host]
            && host == $"127.0.0.1:{callback.Port}"
            && target.StartsWith('/')
            && !target.StartsWith("//", StringComparison.Ordinal)
            && target.Length <= 8192
            && !target.Contains('#')
            ? target
            : null;
    }

    private static async Task Reply(
        NetworkStream stream,
        string status,
        string? location,
        CancellationToken ct
    )
    {
        var head = new StringBuilder($"HTTP/1.1 {status}\r\n");
        if (location != null)
        {
            head.Append("Location: ").Append(location).Append("\r\n");
        }
        head.Append(
            "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\n"
                + "Content-Security-Policy: default-src 'none'\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
        );
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), ct);
    }

    private void Stop(Attempt? attempt)
    {
        if (attempt == null)
        {
            return;
        }
        if (pending == attempt)
        {
            pending = null;
        }
        try
        {
            attempt.Expiry.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already stopped.
        }
        attempt.Listener.Stop();
        attempt.Listener.Dispose();
    }

    private static string RandomToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public void Dispose()
    {
        lock (gate)
        {
            Stop(pending);
        }
        renewal.Dispose();
        discovery.Dispose();
        http.Dispose();
    }
}

internal sealed record ChatGptCallback(string Address, int Port)
{
    public const int DefaultPort = 1456;
    public string Redirect => $"http://127.0.0.1:{Port}/auth/callback";
}
