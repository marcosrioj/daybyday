using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

public sealed class GoogleGrantStore(Machine machine, string? directory = null)
{
    private GoogleGrantStore? Primary { get; init; }
    private string ClientFileName =>
        Primary == null ? "google-client.json" : "google-occurrences-client.json";
    private string GrantFileName =>
        Primary == null ? GoogleCalendarGrant.FileName : "google-occurrences-refresh.json";

    internal GoogleGrantStore ForOccurrences() => new(machine, folder) { Primary = this };

    internal bool CanUse(Client client, string? subject = null) =>
        Primary == null
        || (
            Primary.Settings() is { } original
            && original.Id != client.Id
            && Primary.Read(original) is { } grant
            && (subject == null || subject == grant.Subject)
        );

    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly string? folder = directory ?? Environment.GetEnvironmentVariable("DAY_GOOGLE_DIR");

    internal sealed record Client(string Owner, string Id, string Secret);

    private sealed record WebClient(
        [property: JsonPropertyName("client_id")] string? Id,
        [property: JsonPropertyName("client_secret")] string? Secret
    );

    private sealed record ClientFile([property: JsonPropertyName("web")] WebClient? Web);

    internal Client? Settings()
    {
        try
        {
            var web = ReadPrivate<ClientFile>(ClientFileName)?.Web;
            return web == null ? null : Parse(web.Id, web.Secret);
        }
        catch (Exception error)
            when (error is IOException or UnauthorizedAccessException or JsonException or ApiErrorException)
        {
            return null;
        }
    }

    internal Client Resolve(GoogleClientRequestDto request, Client? current)
    {
        var client =
            request.ClientId == null && request.ClientSecret == null
                ? current
                : Parse(request.ClientId, request.ClientSecret);
        return client ?? throw new ApiErrorException("google_setup_invalid");
    }

    private Client? Parse(string? id, string? secret)
    {
        if (
            !Available
            || id is not { Length: > 28 and <= 256 }
            || !id.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal)
            || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '.'))
            || secret is not { Length: > 0 and <= 512 }
            || secret.Any(c => c is < '!' or > '~')
        )
        {
            return null;
        }
        try
        {
            var email = machine.Read("owner-email").ToLowerInvariant();
            const string suffix = "@gmail.com";
            return
                email.Length > suffix.Length
                && email.Length <= suffix.Length + 64
                && email.EndsWith(suffix, StringComparison.Ordinal)
                && email[..^suffix.Length].All(c => char.IsAsciiLetterOrDigit(c) || c == '.')
                ? new Client(email, id, secret)
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal GoogleCalendarGrant? Read(Client client)
    {
        var grant = ReadPrivate<GoogleCalendarGrant>(GrantFileName);
        if (
            grant == null
            || grant.ClientId != client.Id
            || grant.Email != client.Owner
            || !CanUse(client, grant.Subject)
        )
        {
            return null;
        }
        if (string.IsNullOrWhiteSpace(grant.Subject) || string.IsNullOrWhiteSpace(grant.RefreshToken))
        {
            throw new ApiErrorException("google_reconnect", 503);
        }
        return grant;
    }

    internal void Save(Client? original, Client client, GoogleCalendarGrant grant, CancellationToken ct)
    {
        if (
            !CanUse(client, grant.Subject)
            || Settings() != original
            || Parse(client.Id, client.Secret) != client
            || Primary == null
                && original != null
                && Read(original) is { } previous
                && previous.Subject != grant.Subject
        )
        {
            throw new ApiErrorException("google_consent_invalid");
        }

        // A failed or cancelled consent must never overwrite a working client configuration.
        ct.ThrowIfCancellationRequested();
        if (client != original)
        {
            WritePrivate(ClientFileName, new ClientFile(new WebClient(client.Id, client.Secret)));
        }
        WritePrivate(GrantFileName, grant);
    }

    internal void Disconnect()
    {
        if (Available)
        {
            File.Delete(Path.Combine(folder!, GrantFileName));
        }
    }

    private bool Available =>
        !OperatingSystem.IsWindows()
        && !string.IsNullOrEmpty(folder)
        && Path.IsPathFullyQualified(folder)
        && Directory.Exists(folder);

    private T? ReadPrivate<T>(string name)
        where T : class
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            return null;
        }
        var target = Path.Combine(folder!, name);
        try
        {
            if (File.GetUnixFileMode(target) != Private || File.ResolveLinkTarget(target, false) != null)
            {
                throw new ApiErrorException("google_reconnect", 503);
            }
            return JsonSerializer.Deserialize<T>(File.ReadAllText(target));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private void WritePrivate<T>(string name, T data)
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            throw new ApiErrorException("google_unavailable", 503);
        }
        var target = Path.Combine(folder!, name);
        var temporary = target + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (
                var file = new FileStream(
                    temporary,
                    new FileStreamOptions
                    {
                        Mode = FileMode.CreateNew,
                        Access = FileAccess.Write,
                        Share = FileShare.None,
                        UnixCreateMode = Private,
                    }
                )
            )
            {
                JsonSerializer.Serialize(file, data);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
