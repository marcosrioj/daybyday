using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

public sealed class GoogleGrantStore(Machine machine, string? directory = null)
{
    private GoogleGrantStore? Primary { get; init; }
    private const string FirstUse = "primary";
    private const string ClientFileName = "google-client.json";
    private const string SubjectFileName = "google-owner.json";
    private const string ScheduleClient = "google-occurrences-client.json";
    private const string ScheduleGrant = "google-occurrences-refresh.json";
    private string ClientName => Primary == null ? Location(ClientFileName) : ScheduleClient;
    private string GrantName => Primary == null ? Location(GoogleCalendarGrant.FileName) : ScheduleGrant;
    private const UnixFileMode PrivateFolder = Private | UnixFileMode.UserExecute;
    private static readonly JsonSerializerOptions FileOptions = new() { AllowDuplicateProperties = false };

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
    private volatile bool configured;

    internal sealed record Client(string Owner, string Id, string Secret);

    private sealed record WebClient(
        [property: JsonPropertyName("client_id")] string? Id,
        [property: JsonPropertyName("client_secret")] string? Secret
    );

    private sealed record ClientFile([property: JsonPropertyName("web")] WebClient? Web);

    private sealed record Owner(string Email, string Subject);

    // Files from older releases and terminal imports stay in place. New browser setups publish a
    // complete directory with one atomic rename. A damaged directory must never fall back to legacy files.
    private string Location(string name)
    {
        if (OperatingSystem.IsWindows() || !Available)
        {
            throw new ApiErrorException("google_unavailable", 503);
        }
        var path = Path.Combine(folder!, FirstUse);
        try
        {
            if (
                File.GetAttributes(path) != FileAttributes.Directory
                || File.GetUnixFileMode(path) != PrivateFolder
            )
            {
                throw new ApiErrorException("google_reconnect", 503);
            }
            return Path.Combine(FirstUse, name);
        }
        catch (FileNotFoundException)
        {
            return name;
        }
    }

    internal bool CanSetUp()
    {
        try
        {
            if (
                configured
                || OperatingSystem.IsWindows()
                || !Available
                || File.GetUnixFileMode(folder!) != PrivateFolder
                || ConfiguredEmail() == null
            )
            {
                return false;
            }
            // File.Exists would treat a broken link or an inaccessible client as a first visit.
            var found = Directory
                .EnumerateFileSystemEntries(folder!)
                .Any(entry =>
                    Path.GetFileName(entry)
                        is FirstUse
                            or ClientFileName
                            or SubjectFileName
                            or GoogleCalendarGrant.FileName
                            or ScheduleClient
                            or ScheduleGrant
                            or ".configured"
                );
            if (found)
            {
                configured = true;
            }
            return !configured;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal Client? Settings()
    {
        try
        {
            var web = ReadPrivate<ClientFile>(ClientName)?.Web;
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
        return ConfiguredEmail() is { } owner ? new Client(owner, id, secret) : null;
    }

    private string? ConfiguredEmail()
    {
        try
        {
            var email = machine.Read("owner-email").ToLowerInvariant();
            const string suffix = "@gmail.com";
            return
                email.Length > suffix.Length
                && email.Length <= suffix.Length + 64
                && email.EndsWith(suffix, StringComparison.Ordinal)
                && email[..^suffix.Length].All(c => char.IsAsciiLetterOrDigit(c) || c == '.')
                ? email
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal GoogleCalendarGrant? Read(Client client)
    {
        var grant = ReadPrivate<GoogleCalendarGrant>(GrantName);
        if (
            grant == null
            || grant.ClientId != client.Id
            || grant.Email != client.Owner
            || !CanUse(client, grant.Subject)
            || Primary == null && PinnedOwner() is { } owner && owner != new Owner(grant.Email, grant.Subject)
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

    private Owner? PinnedOwner()
    {
        var location = Location(SubjectFileName);
        var pinned = ReadPrivate<Owner>(location);
        if (pinned == null && location != SubjectFileName)
        {
            // Atomic browser setup always creates this file. Missing means damaged.
            throw new ApiErrorException("google_reconnect", 503);
        }
        return pinned;
    }

    private Owner? LegacyOwner()
    {
        var previous = ReadPrivate<GoogleCalendarGrant>(GoogleCalendarGrant.FileName)
            ?? ReadPrivate<GoogleCalendarGrant>(ScheduleGrant);
        return previous == null ? null : new Owner(previous.Email, previous.Subject);
    }

    private void ConfirmOwner(Owner candidate)
    {
        var pinned = PinnedOwner();
        var expected = pinned ?? LegacyOwner();
        if (
            expected != null && expected != candidate
            || candidate.Email != ConfiguredEmail()
            || candidate.Subject is not { Length: > 0 and <= 255 }
            || string.IsNullOrWhiteSpace(candidate.Subject)
        )
        {
            throw new ApiErrorException("google_consent_invalid");
        }
        if (pinned == null)
        {
            // One-way upgrade. Preserve the verified subject even when both grants are removed.
            WritePrivate(SubjectFileName, candidate, overwrite: false);
        }
    }

    internal void SignIn(Client client, string subject)
    {
        if (Settings() != client)
        {
            throw new ApiErrorException("google_consent_invalid");
        }
        ConfirmOwner(new Owner(client.Owner, subject));
    }

    internal void SetUp(Client client, GoogleCalendarGrant grant, CancellationToken ct)
    {
        if (OperatingSystem.IsWindows() || !CanSetUp() || Parse(client.Id, client.Secret) != client)
        {
            throw new ApiErrorException("google_consent_invalid");
        }
        var stage = ".setup-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(folder!, stage);
        Directory.CreateDirectory(path, PrivateFolder);
        try
        {
            WritePrivate(
                Path.Combine(stage, ClientFileName),
                new ClientFile(new WebClient(client.Id, client.Secret))
            );
            WritePrivate(Path.Combine(stage, GoogleCalendarGrant.FileName), grant);
            WritePrivate(Path.Combine(stage, SubjectFileName), new Owner(client.Owner, grant.Subject));
            ct.ThrowIfCancellationRequested();
            Directory.Move(path, Path.Combine(folder!, FirstUse));
        }
        catch
        {
            Directory.Delete(path, recursive: true);
            throw;
        }

        // The rename is the commit point. A second marker guards against losing the entire
        // directory. The installer also creates it on startup for existing installations.
        configured = true;
        try
        {
            WritePrivate(".configured", true, overwrite: false);
        }
        catch (Exception error)
            when (error is IOException or UnauthorizedAccessException or ApiErrorException)
        {
            // The committed directory and the process guard already prevent a second setup.
        }
    }

    internal void Save(Client? original, Client client, GoogleCalendarGrant grant, CancellationToken ct)
    {
        if (
            !CanUse(client, grant.Subject)
            || Settings() != original
            || Parse(client.Id, client.Secret) != client
        )
        {
            throw new ApiErrorException("google_consent_invalid");
        }

        ct.ThrowIfCancellationRequested();
        if (Primary == null)
        {
            ConfirmOwner(new Owner(client.Owner, grant.Subject));
        }
        if (client != original)
        {
            WritePrivate(ClientName, new ClientFile(new WebClient(client.Id, client.Secret)));
        }
        WritePrivate(GrantName, grant);
    }

    internal void Disconnect()
    {
        if (Available)
        {
            if (Primary == null && PinnedOwner() == null && LegacyOwner() is { } previous)
            {
                ConfirmOwner(previous);
            }
            File.Delete(Path.Combine(folder!, GrantName));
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
            if (File.ResolveLinkTarget(target, false) != null || File.GetUnixFileMode(target) != Private)
            {
                throw new ApiErrorException("google_reconnect", 503);
            }
            return JsonSerializer.Deserialize<T>(File.ReadAllText(target), FileOptions)
                ?? throw new JsonException();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private void WritePrivate<T>(string name, T data, bool overwrite = true)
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
            File.Move(temporary, target, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
