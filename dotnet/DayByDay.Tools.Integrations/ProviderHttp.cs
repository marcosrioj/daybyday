using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DayByDay.Tools.Integrations;

internal sealed class ProviderError(string code, TimeSpan? wait = null) : Exception(code)
{
    public TimeSpan? Wait { get; } = wait;
}

internal static class ProviderHttp
{
    public static HttpClient Create() =>
        new(
            new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = false,
                ConnectTimeout = TimeSpan.FromSeconds(10),
                ConnectCallback = ConnectAsync,
                MaxResponseHeadersLength = 32,
                MaxConnectionsPerServer = 2,
            }
        )
        {
            Timeout = TimeSpan.FromSeconds(60),
            MaxResponseContentBufferSize = 4 * 1024 * 1024,
        };

    // Connect to the checked address directly. TLS still verifies the original host.
    private static async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context,
        CancellationToken ct
    )
    {
        var endpoint = context.DnsEndPoint;
        if (endpoint.Port != 443 || !AllowedHost(endpoint.Host))
        {
            throw new ProviderError("invalid_host");
        }

        var addresses = await Dns.GetHostAddressesAsync(endpoint.Host, AddressFamily.InterNetwork, ct);
        if (addresses.Length == 0 || !addresses.All(IsPublic))
        {
            throw new ProviderError("invalid_address");
        }

        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(addresses, endpoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    internal static bool IsPublic(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var b = address.GetAddressBytes();
        return b[0] is not (0 or 10 or 127 or >= 224)
            && !(b[0] == 100 && b[1] is >= 64 and <= 127)
            && !(b[0] == 169 && b[1] == 254)
            && !(b[0] == 172 && b[1] is >= 16 and <= 31)
            && !(b[0] == 192 && b[1] is 0 or 88 or 168)
            && !(b[0] == 198 && b[1] is 18 or 19 or 51)
            && !(b[0] == 203 && b[1] == 0 && b[2] == 113)
            && !address.Equals(IPAddress.Parse("168.63.129.16"));
    }

    private static bool AllowedHost(string h) =>
        h
            is "auth.openai.com"
                or "api.openai.com"
                or "www.googleapis.com"
                or "oauth2.googleapis.com"
                or "login.microsoftonline.com"
                or "graph.microsoft.com"
        || IsDav(h)
        || IsOneDrive(h);

    private static bool IsDav(string host) =>
        Regex.IsMatch(host, @"\A(?:p[0-9]{1,4}-)?caldav\.icloud\.com\z", RegexOptions.CultureInvariant);

    private static bool IsOneDrive(string host) =>
        host.EndsWith(".1drv.com", StringComparison.Ordinal)
        || host.EndsWith(".onedrive.live.com", StringComparison.Ordinal);

    public static Uri Validate(Uri url, bool dav = false)
    {
        if (
            url.Scheme != "https"
            || !url.IsDefaultPort
            || url.UserInfo != ""
            || url.Fragment != ""
            || !(dav ? IsDav(url.IdnHost) : IsOneDrive(url.IdnHost))
        )
        {
            throw new ProviderError("untrusted_destination");
        }

        return url;
    }

    public static string Segment(string s) =>
        s is "" or "." or ".." || s.Contains('/') || s.Contains('\\') || s.Length > 2048
            ? throw new ProviderError("invalid_id")
            : Uri.EscapeDataString(s);

    public static HttpRequestMessage Bearer(
        HttpMethod method,
        string url,
        string token,
        HttpContent? content = null
    ) =>
        new(method, url)
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) },
            Content = content,
        };

    public static void Check(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        throw new ProviderError(
            (int)response.StatusCode switch
            {
                401 or 403 => "authorization_required",
                404 => "not_found",
                409 or 412 => "conflict",
                410 => "expired",
                429 => "quota",
                507 => "disk_full",
                >= 500 => "temporary",
                _ => "request_rejected",
            },
            response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow)
        );
    }

    public static async Task<JsonElement> JsonAsync(
        HttpClient client,
        HttpRequestMessage message,
        CancellationToken ct
    )
    {
        using (message)
        using (var response = await client.SendAsync(message, ct))
        {
            Check(response);
            if (
                response.Content.Headers.ContentType?.MediaType
                is not ("application/json" or "application/jwk-set+json")
            )
            {
                throw new ProviderError("invalid_type");
            }

            return JsonElement.Parse(await response.Content.ReadAsByteArrayAsync(ct), Strict);
        }
    }

    public static readonly JsonDocumentOptions Strict = new()
    {
        MaxDepth = 32,
        AllowDuplicateProperties = false,
    };

    public static string? Optional(this JsonElement item, string key) =>
        item.TryGetProperty(key, out var value) ? value.GetString() : null;

    public static string Required(this JsonElement item, string key) =>
        item.Optional(key) is { Length: > 0 } s ? s : throw new ProviderError("invalid_response");
}
