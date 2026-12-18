using System.Buffers.Binary;
using System.Formats.Cbor;
using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.WebAuthn.Protocol;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.WebAuthn;

public sealed class WebAuthnTests : IDisposable
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock clock = new();
    private readonly DirectoryInfo temp = Directory.CreateTempSubdirectory();
    private readonly ECDsa authenticator = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly HttpContextAccessor context = new();
    private readonly WebAuthnCeremony service;
    private readonly byte[] credentialId = RandomNumberGenerator.GetBytes(32);
    private string userHandle = "";

    public WebAuthnTests()
    {
        File.WriteAllText(
            Path.Combine(temp.FullName, "machine"),
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        );
        service = new WebAuthnCeremony(new Machine(temp.FullName), clock, context);
        SwitchBrowser();
    }

    private void SwitchBrowser()
    {
        context.HttpContext = new DefaultHttpContext();
        context.HttpContext.Request.Headers.Cookie =
            $"{SessionCookies.Anti}={Crypto.Token()}; {SessionCookies.Cookie}={Crypto.Token()}";
    }

    private static byte[] Client(
        JsonElement options,
        string type,
        string origin = "https://localhost:7443"
    ) =>
        JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                type,
                challenge = options.GetProperty("challenge").GetString(),
                origin,
                crossOrigin = false,
            }
        );

    private static byte[] AuthData(byte flags, uint counter)
    {
        var data = new byte[37];
        SHA256.HashData("localhost"u8, data.AsSpan(0, 32));
        data[32] = flags;
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(33), counter);
        return data;
    }

    // Minimal synthetic ES256 authenticator. Signatures are verified by the real WebAuthn library.
    private JsonElement Registration(JsonElement options, byte flags = 0x45)
    {
        userHandle = options.GetProperty("user").GetProperty("id").GetString()!;
        var point = authenticator.ExportParameters(false).Q;
        var cose = new CborWriter();
        cose.WriteStartMap(5);
        cose.WriteInt32(1);
        cose.WriteInt32(2);
        cose.WriteInt32(3);
        cose.WriteInt32(-7);
        cose.WriteInt32(-1);
        cose.WriteInt32(1);
        cose.WriteInt32(-2);
        cose.WriteByteString(point.X!);
        cose.WriteInt32(-3);
        cose.WriteByteString(point.Y!);
        cose.WriteEndMap();
        byte[] attested = [.. AuthData(flags, 0), .. new byte[16], 0, 32, .. credentialId, .. cose.Encode()];
        var attestation = new CborWriter();
        attestation.WriteStartMap(3);
        attestation.WriteTextString("fmt");
        attestation.WriteTextString("none");
        attestation.WriteTextString("attStmt");
        attestation.WriteStartMap(0);
        attestation.WriteEndMap();
        attestation.WriteTextString("authData");
        attestation.WriteByteString(attested);
        attestation.WriteEndMap();
        var id = WebEncoders.Base64UrlEncode(credentialId);
        return JsonSerializer.SerializeToElement(
            new
            {
                id,
                rawId = id,
                type = "public-key",
                clientExtensionResults = new { },
                response = new
                {
                    clientDataJSON = WebEncoders.Base64UrlEncode(Client(options, "webauthn.create")),
                    attestationObject = WebEncoders.Base64UrlEncode(attestation.Encode()),
                    transports = new[] { "internal" },
                },
            }
        );
    }

    private JsonElement Assertion(
        JsonElement options,
        byte flags = 5,
        uint count = 1,
        string origin = "https://localhost:7443"
    )
    {
        var client = Client(options, "webauthn.get", origin);
        var data = AuthData(flags, count);
        byte[] signed = [.. data, .. SHA256.HashData(client)];
        var signature = authenticator.SignData(
            signed,
            HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence
        );
        var id = WebEncoders.Base64UrlEncode(credentialId);
        return JsonSerializer.SerializeToElement(
            new
            {
                id,
                rawId = id,
                type = "public-key",
                clientExtensionResults = new { },
                response = new
                {
                    clientDataJSON = WebEncoders.Base64UrlEncode(client),
                    authenticatorData = WebEncoders.Base64UrlEncode(data),
                    signature = WebEncoders.Base64UrlEncode(signature),
                    userHandle,
                },
            }
        );
    }

    [Fact]
    public async Task SignedCeremonyConsumesChallengeAndRejectsRegressedCounter()
    {
        var options = service.RegisterOptions();
        Assert.Equal(
            "required",
            options.GetProperty("authenticatorSelection").GetProperty("userVerification").GetString()
        );
        var factor = await service.Register(Registration(options), default);
        var request = service.Options();
        Assert.Equal("required", request.GetProperty("userVerification").GetString());
        Assert.DoesNotContain(WebEncoders.Base64UrlEncode(credentialId), request.GetRawText());
        var response = Assertion(request);
        var next = await service.Verify(factor, response, default);
        await Assert.ThrowsAsync<ApiErrorException>(() => service.Verify(factor, response, default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Verify(next, Assertion(service.Options()), default)
        );
        var updated = await service.Verify(next, Assertion(service.Options(), count: 2), default);
        Assert.NotEqual(next, updated);
    }

    [Fact]
    public async Task RejectsWrongOriginMissingUserVerificationAndCorruption()
    {
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Register(Registration(service.RegisterOptions(), 0x41), default)
        );
        var key = await service.Register(Registration(service.RegisterOptions()), default);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Verify(key, Assertion(service.Options(), flags: 1), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Verify(key, Assertion(service.Options(), origin: "https://localhost:7444"), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() => service.Verify(key, null, default));
        key[^1] ^= 1;
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Verify(key, Assertion(service.Options()), default)
        );
    }

    [Fact]
    public async Task RejectsOtherBrowserPurposeAndExpiredProof()
    {
        var key = await service.Register(Registration(service.RegisterOptions()), default);
        var another = Assertion(service.Options());
        SwitchBrowser();
        await Assert.ThrowsAsync<ApiErrorException>(() => service.Verify(key, another, default));
        var removal = Assertion(service.Options(disable: true));
        await Assert.ThrowsAsync<ApiErrorException>(() => service.Verify(key, removal, default));
        var expired = Assertion(service.Options());
        clock.Now = clock.Now.AddSeconds(91);
        await Assert.ThrowsAsync<ApiErrorException>(() => service.Verify(key, expired, default));
    }

    public void Dispose()
    {
        authenticator.Dispose();
        temp.Delete(true);
    }
}
