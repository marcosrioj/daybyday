using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.McpAccess;

namespace DayByDay.Security.Business.Session.Activity;

public sealed class McpKeyStore(string directory, Func<bool> switchedOn)
{
    public McpKeyStore(string directory, bool enabled = true)
        : this(directory, () => enabled) { }

    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly string path = Path.Combine(directory, "mcp.json");
    private readonly Lock gate = new();

    private sealed record KeyFile(string Key, string[] Scopes);

    private static readonly JsonSerializerOptions FileOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 3,
    };

    private static bool ValidKey(string? key) => key is { Length: 64 } && key.All(char.IsAsciiHexDigitLower);

    private static string? KeyId(KeyFile? file) =>
        file == null
            ? null
            : Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString(file.Key)))[..16];

    // The owner switches the static key off with DAY_MCP_STATIC_KEY in Admin. OAuth tokens keep working. The switch is
    // read every time, so it takes effect at once.
    public bool Enabled => switchedOn();

    public string[] Authenticate(string bearer) => TryAuthenticate(bearer) ?? throw ApiErrorException.Denied;

    public string[]? TryAuthenticate(string bearer)
    {
        if (!Enabled)
        {
            return null;
        }
        lock (gate)
        {
            var file = Read();
            if (
                file != null
                && ValidKey(bearer)
                && CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(file.Key),
                    Convert.FromHexString(bearer)
                )
            )
            {
                return file.Scopes;
            }
        }
        return null;
    }

    public McpAccessDto Status(string? hostname, bool oauthEnabled = false)
    {
        var endpoint =
            Uri.CheckHostName(hostname) == UriHostNameType.Dns && hostname!.Contains('.')
                ? $"https://{hostname}"
                : null;
        lock (gate)
        {
            var file = Read();
            return new McpAccessDto(
                file != null,
                file?.Scopes ?? [],
                endpoint,
                KeyId(file),
                Enabled,
                oauthEnabled
            );
        }
    }

    public string Issue(McpAccessRequestDto request, CancellationToken ct)
    {
        if (!McpScopes.IsValid(request.Scopes))
        {
            throw new ApiErrorException("invalid_scopes");
        }
        if (OperatingSystem.IsWindows())
        {
            throw ApiErrorException.Denied;
        }
        if (!Enabled)
        {
            throw new ApiErrorException("static_key_disabled", 409);
        }

        lock (gate)
        {
            if (KeyId(Read()) != request.ExpectedKeyId)
            {
                throw ApiErrorException.Conflict;
            }
            var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            var temporary = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                using (
                    var output = new FileStream(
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
                    JsonSerializer.Serialize(output, new KeyFile(key, request.Scopes), FileOptions);
                    output.Flush(flushToDisk: true);
                }
                ct.ThrowIfCancellationRequested();
                File.Move(temporary, path, overwrite: true);
                return key;
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }

    public bool Revoke(string expectedKeyId, CancellationToken ct)
    {
        lock (gate)
        {
            if (string.IsNullOrEmpty(expectedKeyId) || KeyId(Read()) != expectedKeyId)
            {
                throw ApiErrorException.Conflict;
            }
            ct.ThrowIfCancellationRequested();
            File.Delete(path);
            return true;
        }
    }

    private KeyFile? Read()
    {
        try
        {
            if (
                OperatingSystem.IsWindows()
                || File.GetUnixFileMode(path) != Private
                || File.ResolveLinkTarget(path, false) != null
                || new FileInfo(path).Length > 4096
            )
            {
                return null;
            }
            var file = JsonSerializer.Deserialize<KeyFile>(File.ReadAllBytes(path), FileOptions);
            if (file?.Scopes == null || !ValidKey(file.Key))
            {
                return null;
            }
            // Older installations can have both retired and active grants on the same key.
            // Ignore only those two grants, and reject malformed files or an empty remainder.
            if (!McpScopes.IsValid(file.Scopes))
            {
                if (file.Scopes.Distinct(StringComparer.Ordinal).Count() != file.Scopes.Length)
                {
                    return null;
                }
                var active = file
                    .Scopes.Where(scope => scope is not ("automation:read" or "automation:write"))
                    .ToArray();
                return McpScopes.IsValid(active) ? file with { Scopes = active } : null;
            }
            return file;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
