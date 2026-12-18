using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.ChangeSession;

public sealed class SessionsChangeSessionCommandHandler(
    ISecurityAttemptGuard attempts,
    IOwnerEnvelopeStore owners,
    Vault vault
) : IRequestHandler<SessionsChangeSessionCommand, bool>
{
    public Task<bool> Handle(SessionsChangeSessionCommand command, CancellationToken ct) =>
        attempts.Attempt("change", () => ChangePassphrase(command.Request, ct), ct);

    private async Task<bool> ChangePassphrase(SessionChangeRequestDto request, CancellationToken ct)
    {
        var (original, owner) = await owners.Read(ct);
        var dek = await owner.Unlock(request.Passphrase);
        try
        {
            if (!vault.Matches(dek))
            {
                throw ApiErrorException.Denied;
            }

            var updated = await owner.Wrap(request.NewPassphrase, request.IdleMinutes, dek);
            if (!await owners.TryReplace(original, updated, ct))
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
