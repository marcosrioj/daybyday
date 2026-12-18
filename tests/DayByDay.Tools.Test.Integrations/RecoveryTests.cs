using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Tools.Integrations;
using Xunit;

namespace DayByDay.Tools.Test.Integrations;

public sealed class RecoveryTests
{
    [Fact]
    public async Task EncryptedProfileSurvivesRestartWithoutKeepingGrant()
    {
        var home = Directory.CreateTempSubdirectory();
        try
        {
            const string phrase = "test example 99108 only";
            Guid id;
            using (var first = new ChatStore(home.FullName))
            {
                var state = await first.OpenAsync(phrase);
                id = state.HostId;
                state.Client = "test-sentinel-issued";
                state.Subject = "test-sentinel-subject";
                state.Last = new(
                    Guid.NewGuid(),
                    state.Client,
                    state.Subject,
                    "sample",
                    "high",
                    1,
                    DateTimeOffset.UtcNow,
                    "outcome_unknown"
                );
                await first.SaveAsync(state);
            }
            using var reopened = new ChatStore(home.FullName);
            var file = new FileInfo(Path.Combine(home.FullName, "providers", "registration"));
            Assert.DoesNotContain("test-sentinel", await File.ReadAllTextAsync(file.FullName));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, file.UnixFileMode);
            var restored = await reopened.OpenAsync(phrase);
            Assert.Equal(id, restored.HostId);
            Assert.Equal("outcome_unknown", restored.Last?.State);
            var ciphertext = await File.ReadAllBytesAsync(file.FullName);
            ciphertext[^1] ^= 1;
            await File.WriteAllBytesAsync(file.FullName, ciphertext);
            await Assert.ThrowsAnyAsync<CryptographicException>(() => reopened.OpenAsync(phrase));
        }
        finally
        {
            home.Delete(true);
        }
    }

    private sealed class SyntheticDrive(byte[] manifest, byte[] age) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            var uri = request.RequestUri!;
            var name = uri.Segments.Last();
            var bytes = name.EndsWith(".age", StringComparison.Ordinal) ? age : manifest;
            if (uri.Host == "test.1drv.com")
            {
                Assert.Null(request.Headers.Authorization);
                var body = new ByteArrayContent(bytes);
                body.Headers.ContentType = new("application/octet-stream");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
            }
            Assert.Equal("graph.microsoft.com", uri.Host);
            object result = name switch
            {
                "drive" => new
                {
                    id = "drive",
                    driveType = "personal",
                    owner = new { user = new { id = "owner" } },
                },
                "daybyday" => new
                {
                    id = "folder",
                    name,
                    folder = new { },
                    parentReference = new { driveId = "drive", path = "/drive/root:/Documents/Apps" },
                },
                _ => new Dictionary<string, object>
                {
                    ["id"] = "file",
                    ["name"] = name,
                    ["file"] = new { },
                    ["size"] = bytes.Length,
                    ["parentReference"] = new { id = "folder", driveId = "drive" },
                    ["@microsoft.graph.downloadUrl"] = "https://test.1drv.com/" + name,
                },
            };
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(result) }
            );
        }
    }

    // Native harness also exercises a real encrypted PostgreSQL dump through this transport.
    private static async Task StageNativeFixture(string root, Guid id)
    {
        Assert.Matches("^/tmp/day test[.][a-zA-Z0-9]{8}$", root);
        var kit = Path.Combine(root, "kit");
        var signer = await BackupPair.ReadKitSignerAsync(kit, default);
        var folder = Path.Combine(root, "backups");
        var manifest = await File.ReadAllBytesAsync(Path.Combine(folder, $"{id:D}.json"));
        var age = await File.ReadAllBytesAsync(Path.Combine(folder, $"{id:D}.age"));
        using var http = new HttpClient(new SyntheticDrive(manifest, age));
        var client = new OneDrive(
            http,
            new Grant
            {
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1),
                Access = "test",
                Client = "test",
                Scopes = ["Files.Read"],
            },
            TimeProvider.System
        );
        var destination = await client.ResolveAsync(default);
        var pair = await client.RecoverAsync(destination, id, signer, default);
        var path = await pair.StageAsync(default);
        Directory.Move(path, Path.Combine(root, "downloaded"));
    }

    [Fact]
    public async Task DownloadUsesOnlyOriginalSignerAndNoActiveDatabase()
    {
        if (Environment.GetEnvironmentVariable("DAY_SYNTHETIC_PAIR") is { } nativeId)
        {
            await StageNativeFixture(Environment.GetEnvironmentVariable("tmp")!, Guid.Parse(nativeId));
        }

        var kit = Directory.CreateTempSubdirectory();
        string? staged = null;
        try
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var pem = Encoding.UTF8.GetBytes(key.ExportSubjectPublicKeyInfoPem());
            await File.WriteAllBytesAsync(Path.Combine(kit.FullName, "verify.pem"), pem);
            await File.WriteAllTextAsync(
                Path.Combine(kit.FullName, "verify.sha256"),
                Convert.ToHexStringLower(SHA256.HashData(pem))
            );
            var signer = await BackupPair.ReadKitSignerAsync(kit.FullName, default);
            var id = Guid.NewGuid();
            var age = "age-encryption.org/v1\nsynthetic"u8.ToArray();
            var payload = JsonSerializer.SerializeToUtf8Bytes(
                new
                {
                    id,
                    format = 1,
                    size = age.Length,
                    sha256 = Convert.ToHexStringLower(SHA256.HashData(age)),
                }
            );
            var signature = key.SignData(
                payload,
                HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence
            );
            var manifest = JsonSerializer.SerializeToUtf8Bytes(new { payload, signature });
            using var http = new HttpClient(new SyntheticDrive(manifest, age));
            var drive = new OneDrive(
                http,
                new Grant
                {
                    ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1),
                    Access = "test",
                    Client = "test",
                    Scopes = ["Files.Read"],
                },
                TimeProvider.System
            );
            var destination = await drive.ResolveAsync(default);
            var pair = await drive.RecoverAsync(destination, id, signer, default);
            staged = await pair.StageAsync(default);
            Assert.Equal(age, await File.ReadAllBytesAsync(Path.Combine(staged, $"{id:D}.age")));
            Assert.Equal(manifest, await File.ReadAllBytesAsync(Path.Combine(staged, $"{id:D}.json")));
            await Assert.ThrowsAsync<ProviderError>(() => drive.UploadAsync(destination, pair, default));
            age[^1] ^= 1;
            await Assert.ThrowsAsync<ProviderError>(() =>
                drive.RecoverAsync(destination, id, signer, default)
            );
        }
        finally
        {
            kit.Delete(true);
            if (staged != null)
            {
                Directory.Delete(staged, true);
            }
        }
    }
}
