using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.WebAuthn.Abstractions;
using DayByDay.Security.Common.Domain;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Security.Business.WebAuthn.Protocol;

public sealed class WebAuthnCeremony(Machine machine, TimeProvider clock, IHttpContextAccessor context)
    : IWebAuthnCeremony
{
    private const string Origin = "https://localhost:7443";
    private const string Purpose = "owner/webauthn/v1";
    private readonly Dictionary<string, PendingChallenge> challenges = [];
    private readonly Lock gate = new();
    private readonly Fido2 fido = new(
        new Fido2Configuration
        {
            RPID = "localhost",
            RPName = "DayByDay",
            Origins = new HashSet<string> { Origin },
            Timeout = 90000,
            ChallengeSize = 32,
        }
    );

    private string Binding(string operation)
    {
        var cookies = context.HttpContext?.Request.Cookies ?? throw ApiErrorException.Denied;
        if (cookies[SessionCookies.Anti] is not { Length: 64 } csrf)
        {
            throw ApiErrorException.Denied;
        }

        var session =
            operation == "unlock" ? ""
            : cookies[SessionCookies.Cookie] is { Length: 64 } token ? token
            : throw ApiErrorException.Denied;
        return Crypto.Digest($"{operation}/{csrf}/{session}");
    }

    private void Remember(string operation, object options)
    {
        var binding = Binding(operation);
        lock (gate)
        {
            var now = clock.GetUtcNow();
            foreach (
                var expired in challenges.Where(p => p.Value.ExpiresUtc <= now).Select(p => p.Key).ToArray()
            )
            {
                challenges.Remove(expired);
            }

            if (challenges.Count >= 128 && !challenges.ContainsKey(binding))
            {
                throw new ApiErrorException("rate_limit", 429);
            }

            challenges[binding] = new(now.AddSeconds(90), options);
        }
    }

    private T Consume<T>(string operation)
    {
        lock (gate)
        {
            if (
                !challenges.Remove(Binding(operation), out var challenge)
                || challenge.ExpiresUtc <= clock.GetUtcNow()
                || challenge.Options is not T options
            )
            {
                throw ApiErrorException.Denied;
            }

            return options;
        }
    }

    public JsonElement RegisterOptions()
    {
        var options = fido.RequestNewCredential(
            new RequestNewCredentialParams
            {
                User = new Fido2User
                {
                    Id = RandomNumberGenerator.GetBytes(32),
                    Name = "DayByDay",
                    DisplayName = "DayByDay",
                },
                AuthenticatorSelection = new AuthenticatorSelection
                {
                    ResidentKey = ResidentKeyRequirement.Required,
                    UserVerification = UserVerificationRequirement.Required,
                },
                PubKeyCredParams = [PubKeyCredParam.ES256, PubKeyCredParam.RS256],
                AttestationPreference = AttestationConveyancePreference.None,
            }
        );
        Remember("create", options);
        return JsonElement.Parse(options.ToJson());
    }

    public JsonElement Options(bool disable = false)
    {
        // Discoverable credentials keep stable identifiers out of the pre-login response.
        var options = fido.GetAssertionOptions(
            new GetAssertionOptionsParams { UserVerification = UserVerificationRequirement.Required }
        );
        Remember(disable ? "remove" : "unlock", options);
        return JsonElement.Parse(options.ToJson());
    }

    private static void Validate(JsonElement input, byte[] rawId, byte[] clientData, string type)
    {
        if (
            rawId.Length is < 1 or > 1023
            || input.GetProperty("type").GetString() != "public-key"
            || input.GetProperty("id").GetString() != WebEncoders.Base64UrlEncode(rawId)
        )
        {
            throw ApiErrorException.Denied;
        }

        var data = JsonElement.Parse(
            clientData,
            new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false }
        );
        if (
            data.GetProperty("type").GetString() != type
            || data.GetProperty("origin").GetString() != Origin
            || data.TryGetProperty("topOrigin", out _)
            || (data.TryGetProperty("crossOrigin", out var cross) && cross.GetBoolean())
        )
        {
            throw ApiErrorException.Denied;
        }
    }

    public async Task<byte[]> Register(JsonElement input, CancellationToken ct)
    {
        var options = Consume<CredentialCreateOptions>("create");
        try
        {
            var raw = input.Deserialize<AuthenticatorAttestationRawResponse>()
                ?? throw ApiErrorException.Denied;
            Validate(input, raw.RawId, raw.Response.ClientDataJson, "webauthn.create");
            if (AuthenticatorAttestationResponse.Parse(raw).AttestationObject.Fmt != "none")
            {
                throw ApiErrorException.Denied;
            }

            var credential = await fido.MakeNewCredentialAsync(
                new MakeNewCredentialParams
                {
                    AttestationResponse = raw,
                    OriginalOptions = options,
                    // The sole owner has no credential at enrolment. Replacement compares
                    // the original signed owner with the stored value before writing.
                    IsCredentialIdUniqueToUserCallback = (candidate, _) =>
                        Task.FromResult(candidate.CredentialId.AsSpan().SequenceEqual(raw.RawId)),
                },
                ct
            );
            if (!credential.Id.AsSpan().SequenceEqual(raw.RawId))
            {
                throw ApiErrorException.Denied;
            }

            return machine.Protect(
                Purpose,
                new WebAuthnKey(
                    credential.Id,
                    options.User.Id,
                    credential.PublicKey,
                    credential.SignCount,
                    credential.IsBackupEligible
                )
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw ApiErrorException.Denied;
        }
    }

    public async Task<byte[]> Verify(
        byte[] factor,
        JsonElement? assertion,
        CancellationToken ct,
        bool disable = false
    )
    {
        var options = Consume<AssertionOptions>(disable ? "remove" : "unlock");
        try
        {
            var key = machine.Verify<WebAuthnKey>(Purpose, factor);
            var input = assertion ?? throw ApiErrorException.Denied;
            var raw = input.Deserialize<AuthenticatorAssertionRawResponse>()
                ?? throw ApiErrorException.Denied;
            Validate(input, raw.RawId, raw.Response.ClientDataJson, "webauthn.get");
            if (
                !CryptographicOperations.FixedTimeEquals(raw.RawId, key.Id)
                || !CryptographicOperations.FixedTimeEquals(raw.Response.UserHandle, key.User)
                || AuthenticatorAssertionResponse.Parse(raw).AuthenticatorData.IsBackupEligible
                    != key.BackupEligible
            )
            {
                throw ApiErrorException.Denied;
            }

            var result = await fido.MakeAssertionAsync(
                new MakeAssertionParams
                {
                    AssertionResponse = raw,
                    OriginalOptions = options,
                    StoredPublicKey = key.PublicKey,
                    StoredSignatureCounter = key.Counter,
                    IsUserHandleOwnerOfCredentialIdCallback = (candidate, _) =>
                        Task.FromResult(
                            candidate.CredentialId.AsSpan().SequenceEqual(key.Id)
                                && candidate.UserHandle.AsSpan().SequenceEqual(key.User)
                        ),
                },
                ct
            );
            return machine.Protect(Purpose, key with { Counter = result.SignCount });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw ApiErrorException.Denied;
        }
    }
}
