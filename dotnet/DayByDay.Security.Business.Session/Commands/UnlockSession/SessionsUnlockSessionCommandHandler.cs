using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Notifications;
using DayByDay.Security.Business.WebAuthn.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.UnlockSession;

public sealed class SessionsUnlockSessionCommandHandler(
    ISecurityAttemptGuard attempts,
    IOwnerEnvelopeStore owners,
    Vault vault,
    IWebAuthnCeremony ceremony,
    VaultUnlockNotifier notifier
) : IRequestHandler<SessionsUnlockSessionCommand, string>
{
    public Task<string> Handle(SessionsUnlockSessionCommand command, CancellationToken ct) =>
        attempts.Attempt(
            "unlock",
            async () =>
            {
                var session = await Unlock(command.Request, ct);
                await notifier.Notify(ct);
                return session;
            },
            ct
        );

    private async Task<string> Unlock(SessionUnlockRequestDto request, CancellationToken ct)
    {
        var (original, owner) = await owners.Read(ct);
        var dek = await owner.Unlock(request.Passphrase);
        try
        {
            if (owner.Factor is { } factor)
            {
                var verified = await ceremony.Verify(factor, request.Assertion, ct);
                if (
                    verified is not { Length: > 0 }
                    || !await owners.TryReplace(original, owner with { Factor = verified }, ct)
                )
                {
                    throw ApiErrorException.Denied;
                }
            }
            return vault.Start(dek, owner.Idle);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
        }
    }
}
