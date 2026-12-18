using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.WebAuthn.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.WebAuthn.Commands.ConfigureFactor;

public sealed class WebAuthnConfigureFactorCommandHandler(
    ISecurityAttemptGuard attempts,
    IOwnerEnvelopeStore owners,
    Vault vault,
    IWebAuthnCeremony ceremony
) : IRequestHandler<WebAuthnConfigureFactorCommand, bool>
{
    public Task<bool> Handle(WebAuthnConfigureFactorCommand command, CancellationToken ct) =>
        attempts.Attempt(
            command.Request.Enabled ? "webauthn.enable" : "webauthn.disable",
            () => Configure(command, ct),
            ct
        );

    private async Task<bool> Configure(WebAuthnConfigureFactorCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var (original, owner) = await owners.Read(ct);
        if ((owner.Factor != null) == request.Enabled)
        {
            throw ApiErrorException.Conflict;
        }

        var dek = await owner.Unlock(request.Passphrase);
        try
        {
            if (!vault.Matches(dek))
            {
                throw ApiErrorException.Denied;
            }

            byte[]? factor = null;
            if (request.Enabled)
            {
                factor = await ceremony.Register(request.Credential, ct);
            }
            else
            {
                await ceremony.Verify(owner.Factor!, request.Credential, ct, disable: true);
            }

            var updated = await owner.Wrap(request.Passphrase, owner.Idle, dek);
            vault.Authorize(command.SessionToken);
            if (!await owners.TryReplace(original, updated with { Factor = factor }, ct))
            {
                throw ApiErrorException.Conflict;
            }

            vault.Lock();
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
        }
    }
}
