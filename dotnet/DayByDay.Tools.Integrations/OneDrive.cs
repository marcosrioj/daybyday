using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace DayByDay.Tools.Integrations;

internal sealed record Destination(string OwnerId, string DriveId, string ItemId)
{
    public const string Path = "Documents/Apps/daybyday";
}

internal sealed class OneDrive(HttpClient client, Grant grant, TimeProvider clock)
{
    private const string Graph = "https://graph.microsoft.com/v1.0/me/drive";
    private const int ChunkSize = 16 * 320 * 1024;

    private Task<JsonElement> GetAsync(string path, CancellationToken ct) =>
        ProviderHttp.JsonAsync(client, ProviderHttp.Bearer(HttpMethod.Get, Graph + path, grant.Access), ct);

    public async Task<Destination> ResolveAsync(CancellationToken ct)
    {
        if (grant.ExpiresUtc <= clock.GetUtcNow())
        {
            throw new ProviderError("authorization_required");
        }

        var drive = await GetAsync("?$select=id,owner,driveType", ct);
        var folder = await GetAsync(
            "/root:/" + Destination.Path + "?$select=id,name,folder,parentReference,remoteItem",
            ct
        );
        var parent = folder.GetProperty("parentReference");
        if (
            drive.Required("driveType") != "personal"
            || folder.Required("name") != "daybyday"
            || folder.GetProperty("folder").ValueKind != JsonValueKind.Object
            || folder.TryGetProperty("remoteItem", out _)
            || parent.Required("driveId") != drive.Required("id")
            || !parent.Required("path").EndsWith("/root:/Documents/Apps", StringComparison.Ordinal)
        )
        {
            throw new ProviderError("wrong_folder");
        }

        return new(
            drive.GetProperty("owner").GetProperty("user").Required("id"),
            drive.Required("id"),
            folder.Required("id")
        );
    }

    public async Task UploadAsync(Destination approved, BackupPair pair, CancellationToken ct)
    {
        if (!grant.Scopes.Contains(Authorization.OneDriveScope, StringComparer.OrdinalIgnoreCase))
        {
            throw new ProviderError("scope_missing");
        }

        foreach (var (name, data) in pair.Parts())
        {
            if (await ResolveAsync(ct) != approved)
            {
                throw new ProviderError("folder_moved");
            }

            await UploadFileAsync(approved, name, data, ct);
            if (await ResolveAsync(ct) != approved)
            {
                throw new ProviderError("folder_moved");
            }
        }
    }

    public async Task<BackupPair> RecoverAsync(
        Destination approved,
        Guid id,
        string kitSigner,
        CancellationToken ct
    )
    {
        async Task<byte[]> FetchAsync(string name, int max)
        {
            if (await ResolveAsync(ct) != approved)
            {
                throw new ProviderError("folder_moved");
            }

            var metadata = await GetAsync(
                "/items/" + ProviderHttp.Segment(approved.ItemId) + ":/" + name,
                ct
            );
            var parent = metadata.GetProperty("parentReference");
            var length = metadata.GetProperty("size").GetInt32();
            if (
                length < 1
                || length > max
                || metadata.Required("name") != name
                || !metadata.TryGetProperty("file", out _)
                || metadata.TryGetProperty("remoteItem", out _)
                || parent.Required("id") != approved.ItemId
                || parent.Required("driveId") != approved.DriveId
            )
            {
                throw new ProviderError("invalid_file");
            }

            return await DownloadAsync(metadata, length, ct);
        }

        var manifest = await FetchAsync($"{id:D}.json", 8191);
        var encrypted = await FetchAsync($"{id:D}.age", BackupPair.MaxSize);
        // An independent recovery installation only has the old kit, not the old machine configuration.
        // Recipient matching and age decryption happen later inside the isolated recovery utility.
        return BackupPair.Verify(id, kitSigner, null, manifest, encrypted);
    }

    // The name is stable for a backup ID. A replay first reconciles the existing immutable bytes.
    private async Task UploadFileAsync(
        Destination target,
        string name,
        ReadOnlyMemory<byte> data,
        CancellationToken ct
    )
    {
        var item = "/items/" + ProviderHttp.Segment(target.ItemId) + ":/" + ProviderHttp.Segment(name);
        try
        {
            var existing = await GetAsync(item, ct);
            await VerifyFileAsync(existing, target, name, data, ct);
            return;
        }
        catch (ProviderError error) when (error.Message == "not_found")
        {
            // Conflict behavior also protects against concurrent creation after this lookup.
        }
        var body = new Dictionary<string, object>
        {
            ["item"] = new Dictionary<string, string>
            {
                ["@microsoft.graph.conflictBehavior"] = "fail",
                ["name"] = name,
            },
        };
        var post = ProviderHttp.Bearer(
            HttpMethod.Post,
            Graph + item + ":/createUploadSession",
            grant.Access,
            JsonContent.Create(body)
        );
        var session = await ProviderHttp.JsonAsync(client, post, ct);
        var url = ProviderHttp.Validate(new Uri(session.Required("uploadUrl")));
        var expiration = session.GetProperty("expirationDateTime").GetDateTimeOffset();
        int retries = 0;
        int start = 0;
        while (start < data.Length)
        {
            if (clock.GetUtcNow() >= expiration)
            {
                throw new ProviderError("expired");
            }

            int length = Math.Min(ChunkSize, data.Length - start);
            var content = new ReadOnlyMemoryContent(data.Slice(start, length));
            content.Headers.ContentRange = new ContentRangeHeaderValue(
                start,
                start + length - 1,
                data.Length
            );
            JsonElement reply;
            try
            {
                // No Graph credential goes to the pre-authorized endpoint.
                reply = await ProviderHttp.JsonAsync(
                    client,
                    new(HttpMethod.Put, url) { Content = content },
                    ct
                );
                if (reply.Optional("id") is { } completed)
                {
                    var finished = await GetAsync(item, ct);
                    if (finished.Required("id") != completed)
                    {
                        throw new ProviderError("conflict");
                    }

                    await VerifyFileAsync(finished, target, name, data, ct);
                    return;
                }
            }
            catch (Exception ex)
                when (ex is HttpRequestException or ProviderError { Message: "temporary" or "quota" }
                    || (ex is OperationCanceledException && !ct.IsCancellationRequested)
                )
            {
                var wait = (ex as ProviderError)?.Wait
                    ?? TimeSpan.FromSeconds(Math.Pow(2, retries) + Random.Shared.NextDouble());
                if (++retries > 3 || wait.TotalSeconds is < 0 or > 60)
                {
                    throw;
                }

                await Task.Delay(wait, clock, ct);
                reply = await ProviderHttp.JsonAsync(client, new(HttpMethod.Get, url), ct);
            }
            var range = reply.GetProperty("nextExpectedRanges").EnumerateArray().Single().GetString() ?? "";
            if (
                !range.EndsWith('-')
                || !int.TryParse(range[..^1], out int next)
                || next < start
                || next > start + length
                || next % ChunkSize != 0
                || (next == start && ++retries > 3)
            )
            {
                throw new ProviderError("invalid_range");
            }

            start = next;
        }
        throw new ProviderError("upload_unconfirmed");
    }

    private async Task VerifyFileAsync(
        JsonElement remote,
        Destination target,
        string name,
        ReadOnlyMemory<byte> expected,
        CancellationToken ct
    )
    {
        var parent = remote.GetProperty("parentReference");
        if (
            parent.Required("id") != target.ItemId
            || parent.Required("driveId") != target.DriveId
            || remote.Required("name") != name
            || remote.GetProperty("size").GetInt64() != expected.Length
            || !remote.TryGetProperty("file", out _)
            || remote.TryGetProperty("remoteItem", out _)
        )
        {
            throw new ProviderError("conflict");
        }

        var bytes = await DownloadAsync(remote, expected.Length, ct);
        if (!SHA256.HashData(bytes).AsSpan().SequenceEqual(SHA256.HashData(expected.Span)))
        {
            throw new ProviderError("remote_mismatch");
        }
    }

    private async Task<byte[]> DownloadAsync(JsonElement metadata, int size, CancellationToken ct)
    {
        var url = ProviderHttp.Validate(new Uri(metadata.Required("@microsoft.graph.downloadUrl")));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        using var response = await client.GetAsync(
            url,
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token
        );
        ProviderHttp.Check(response);
        if (
            response.Content.Headers.ContentType?.MediaType
                is not ("application/octet-stream" or "application/json" or "application/age")
            || response.Content.Headers.ContentLength is long length && length != size
        )
        {
            throw new ProviderError("invalid_file");
        }

        var bytes = new byte[size];
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        await stream.ReadExactlyAsync(bytes, timeout.Token);
        if (await stream.ReadAsync(new byte[1], timeout.Token) != 0)
        {
            throw new ProviderError("invalid_file");
        }

        return bytes;
    }
}
