using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Api.Host.Google;

// Google as an account provider: signing in, and connecting the account whose tasks, calendar and mail a user wants in
// DayByDay. Any verified Google account can do both.
public sealed class GoogleAccount(GoogleClient? client, TimeProvider clock, HttpClient http)
    : IAccountProvider,
        IDisposable
{
    internal const string TokenUrl = "https://oauth2.googleapis.com/token";
    private const string AuthorizeUrl = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string Scope = "https://www.googleapis.com/auth/";

    // Tasks and Calendar are the reason to connect, so both are needed. Mail stays optional: declining it keeps the
    // rest, and managing mail is optional on top of reading and sending.
    private static readonly string[] Required = [Scope + "calendar.events.owned", Scope + "tasks"];
    private static readonly string[] Mail = [Scope + "gmail.send", Scope + "gmail.readonly"];
    private const string Manage = Scope + "gmail.modify";

    private readonly GoogleIdentity identity = new(http, clock);

    public string Id => "google";

    public string Name => "Google";

    public bool Configured => client != null;

    public bool SignIn => true;

    public string[] Capabilities { get; } =
    [
        Security.Common.Domain.Capabilities.Tasks,
        Security.Common.Domain.Capabilities.Calendar,
        Security.Common.Domain.Capabilities.Mail,
        Security.Common.Domain.Capabilities.MailManage,
    ];

    private sealed record CodeResponse(
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("token_type")] string? Type,
        [property: JsonPropertyName("id_token")] string? IdToken,
        string? Scope
    );

    private sealed record RefreshResponse(
        [property: JsonPropertyName("access_token")] string? Access,
        [property: JsonPropertyName("token_type")] string? Type,
        [property: JsonPropertyName("expires_in")] int Seconds
    );

    private GoogleClient Client => client ?? throw new ApiErrorException("provider_not_configured", 409);

    public string Authorize(ConsentAttempt attempt)
    {
        var query = new Dictionary<string, string?>
        {
            ["client_id"] = Client.Id,
            ["redirect_uri"] = attempt.Callback,
            ["response_type"] = "code",
            ["scope"] = "openid email",
            ["state"] = attempt.State,
            ["nonce"] = attempt.Nonce,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = WebEncoders.Base64UrlEncode(
                SHA256.HashData(Encoding.ASCII.GetBytes(attempt.Verifier))
            ),
        };
        if (attempt.Purpose == ConsentPurpose.Connect)
        {
            query["scope"] = string.Join(' ', ["openid", "email", .. Required, .. Mail, Manage]);
            query["access_type"] = "offline";
            query["prompt"] = "consent select_account";
        }
        else
        {
            query["prompt"] = "select_account";
        }
        return QueryHelpers.AddQueryString(AuthorizeUrl, query);
    }

    public async Task<ProviderAccount> Exchange(ConsentAttempt attempt, string code, CancellationToken ct)
    {
        using var form = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["client_id"] = Client.Id,
                ["client_secret"] = Client.Secret,
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = attempt.Verifier,
                ["redirect_uri"] = attempt.Callback,
            }
        );
        using var response = await http.PostAsync(TokenUrl, form, ct);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<CodeResponse>(ct);
        if (result?.IdToken is not { Length: > 0 and <= 16384 } || !Bearer(result.Type))
        {
            throw ApiErrorException.Denied;
        }
        var (subject, email) = await identity.Verify(result.IdToken, Client.Id, attempt.Nonce, ct);
        if (attempt.Purpose == ConsentPurpose.SignIn)
        {
            return new(subject, email, null);
        }
        var granted = (result.Scope ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (
            result.RefreshToken is not { Length: > 0 and <= 8192 } refresh
            || string.IsNullOrWhiteSpace(refresh)
            || !Required.All(granted.Contains)
        )
        {
            throw ApiErrorException.Denied;
        }
        return new(subject, email, new(Id, subject, email, Client.Id, refresh, Allowed(granted)));
    }

    private static string[] Allowed(string[] granted)
    {
        var allowed = new List<string>
        {
            Security.Common.Domain.Capabilities.Tasks,
            Security.Common.Domain.Capabilities.Calendar,
        };
        if (Mail.All(granted.Contains))
        {
            allowed.Add(Security.Common.Domain.Capabilities.Mail);
            if (granted.Contains(Manage))
            {
                allowed.Add(Security.Common.Domain.Capabilities.MailManage);
            }
        }
        return [.. allowed];
    }

    public async Task<ProviderToken?> Refresh(IntegrationGrant grant, CancellationToken ct)
    {
        if (client == null || grant.ClientId != client.Id)
        {
            return null;
        }
        using var form = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["client_id"] = client.Id,
                ["client_secret"] = client.Secret,
                ["refresh_token"] = grant.RefreshToken,
                ["grant_type"] = "refresh_token",
            }
        );
        using var response = await http.PostAsync(TokenUrl, form, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
        {
            throw Reconnect();
        }
        response.EnsureSuccessStatusCode();
        try
        {
            var result = await response.Content.ReadFromJsonAsync<RefreshResponse>(ct);
            return
                result?.Access is { Length: > 0 and <= 8192 } token
                && result.Seconds > 0
                && Bearer(result.Type)
                ? new(token, TimeSpan.FromSeconds(result.Seconds))
                : throw Reconnect();
        }
        catch (JsonException)
        {
            throw Reconnect();
        }
    }

    private static bool Bearer(string? type) =>
        string.Equals(type, "Bearer", StringComparison.OrdinalIgnoreCase);

    private static ApiErrorException Reconnect() => new("provider_reconnect", 503);

    public void Dispose()
    {
        identity.Dispose();
        http.Dispose();
    }
}
