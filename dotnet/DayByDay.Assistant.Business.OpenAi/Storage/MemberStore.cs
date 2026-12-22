using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Assistant.Business.OpenAi.Platform;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Assistant.Business.OpenAi.Storage;

// One member's key and model choice, kept as one encrypted document in the Security database. The document is a
// JSON object with one entry for each name that the private files used (openai.json and platform.json), so the
// OpenAI feature reads and writes the same documents wherever they live.
//
// Members who used the earlier private files, DAY_OPENAI_DIR/users/<id>, move over without losing anything. The
// first read after the update copies the files into the vault, reads the row back and compares it, and only then
// deletes the files. If the vault cannot take the copy, the files stay and are read as before.
// Nothing new is ever written to a plaintext file.
internal sealed class MemberStore(Guid userId, IOpenAiKeyVault? vault, PrivateFile legacy) : IOpenAiStore
{
    // The two documents a member could have in a private file. A member never signs in with ChatGPT.
    private static readonly string[] Names = [OpenAiChoice.FileName, PlatformProfile.FileName];
    private readonly Lock gate = new();

    public T? Read<T>(string name)
        where T : class
    {
        lock (gate)
        {
            return Current().TryGetPropertyValue(name, out var node) && node != null
                ? node.Deserialize<T>() ?? throw Unavailable()
                : null;
        }
    }

    public void Write<T>(string name, T value)
    {
        lock (gate)
        {
            var document = Current();
            document[name] = JsonSerializer.SerializeToNode(value);
            var bytes = Serialize(document);
            Vault().Write(userId, bytes);
            // A file that the first read could not move is moved now that the vault took a write.
            Settle(bytes);
        }
    }

    // Deletes the row and any file left from before. Nothing of the member's key remains.
    public void Remove()
    {
        lock (gate)
        {
            DeleteLegacy();
            vault?.Remove(userId);
        }
    }

    private JsonObject Current()
    {
        byte[]? stored = null;
        ApiErrorException? unavailable = null;
        try
        {
            stored = Vault().Read(userId);
        }
        catch (ApiErrorException error)
        {
            unavailable = error;
        }
        if (stored != null)
        {
            var document = Parse(stored);
            // A file can survive only when an earlier delete failed. The vault already holds the truth.
            DeleteLegacy();
            return document;
        }
        var old = Legacy();
        if (old == null)
        {
            return unavailable == null ? new JsonObject() : throw unavailable;
        }
        if (unavailable == null)
        {
            var bytes = Serialize(old);
            try
            {
                Vault().Write(userId, bytes);
                Settle(bytes);
            }
            catch (ApiErrorException)
            {
                // The files stay where they are and the request is answered from them, as before the update.
            }
        }
        return old;
    }

    // Reads the row back and removes the files only when it holds exactly what the files held.
    private void Settle(byte[] expected)
    {
        try
        {
            if (Vault().Read(userId).AsSpan().SequenceEqual(expected))
            {
                DeleteLegacy();
            }
        }
        catch (ApiErrorException)
        {
            // Without a confirmed read the files stay, and the next read tries again.
        }
    }

    private JsonObject? Legacy()
    {
        JsonObject? found = null;
        foreach (var name in Names)
        {
            if (legacy.ReadText(name) is not { } text)
            {
                continue;
            }
            found ??= new JsonObject();
            try
            {
                found[name] = JsonNode.Parse(text) ?? throw Unavailable();
            }
            catch (JsonException)
            {
                throw Unavailable();
            }
        }
        return found;
    }

    private void DeleteLegacy()
    {
        try
        {
            foreach (var name in Names)
            {
                legacy.Delete(name);
            }
            legacy.DeleteEmptyDirectory();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The row is complete. A file that cannot be deleted is tried again at the next read.
        }
    }

    private IOpenAiKeyVault Vault() => vault ?? throw Unavailable();

    private static byte[] Serialize(JsonObject document) => JsonSerializer.SerializeToUtf8Bytes(document);

    private static JsonObject Parse(byte[] bytes)
    {
        try
        {
            return JsonNode.Parse(bytes) as JsonObject ?? throw Unavailable();
        }
        catch (JsonException)
        {
            throw Unavailable();
        }
    }

    private static ApiErrorException Unavailable() => new("openai_storage_unavailable", 503);
}
