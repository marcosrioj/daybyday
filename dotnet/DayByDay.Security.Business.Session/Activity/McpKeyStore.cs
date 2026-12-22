using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Activity;

// The owner's static MCP key. Only a SHA-256 hash of the key is kept, in the owner's private documents. The key itself
// is shown once when it is issued and cannot be read back.
public sealed class McpKeyStore(IUserDocuments documents, Func<bool> switchedOn)
{
    public McpKeyStore(IUserDocuments documents, bool enabled = true)
        : this(documents, () => enabled) { }

    internal const string Document = "mcp-key";
    private readonly Lock gate = new();

    private sealed record KeyFile(string KeyHash, string[] Scopes);

    private static readonly JsonSerializerOptions FileOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 3,
    };

    private static bool ValidHex(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);

    // The first 16 characters of the key's hash. It names a key without revealing it.
    private static string? KeyId(KeyFile? file) => file?.KeyHash[..16];

    private static byte[] Hash(string hexKey) => SHA256.HashData(Convert.FromHexString(hexKey));

    // The owner switches the static key off with DAY_MCP_STATIC_KEY in Admin. OAuth tokens keep working. The switch is
    // read every time, so it takes effect at once.
    public bool Enabled => switchedOn();

    public string[] Authenticate(string bearer) => TryAuthenticate(bearer) ?? throw ApiErrorException.Denied;

    public string[]? TryAuthenticate(string bearer)
    {
        if (!Enabled || !ValidHex(bearer))
        {
            return null;
        }
        lock (gate)
        {
            var file = Read();
            return
                file != null
                && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(file.KeyHash), Hash(bearer))
                ? file.Scopes
                : null;
        }
    }

    // The owner's key and scopes with the address to hand to an assistant, or none while no tunnel is configured.
    public McpAccessDto Status(string? endpoint, bool oauthEnabled = false)
    {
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
            ct.ThrowIfCancellationRequested();
            documents.Write(
                OwnerUser.OwnerId,
                Document,
                JsonSerializer.Serialize(
                    new KeyFile(Convert.ToHexStringLower(Hash(key)), request.Scopes),
                    FileOptions
                )
            );
            return key;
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
            documents.Delete(OwnerUser.OwnerId, Document);
            return true;
        }
    }

    private KeyFile? Read()
    {
        try
        {
            var file = documents.Read(OwnerUser.OwnerId, Document) is { } text
                ? JsonSerializer.Deserialize<KeyFile>(text, FileOptions)
                : null;
            return file?.Scopes != null && ValidHex(file.KeyHash) && McpScopes.IsValid(file.Scopes)
                ? file
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
