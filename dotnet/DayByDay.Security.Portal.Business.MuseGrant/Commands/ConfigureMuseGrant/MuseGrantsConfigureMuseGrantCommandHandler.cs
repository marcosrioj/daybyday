using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.Models;
using MediatR;

namespace DayByDay.Security.Portal.Business.MuseGrant.Commands.ConfigureMuseGrant;

public sealed class MuseGrantsConfigureMuseGrantCommandHandler(
    ISecurityAttemptGuard attempts,
    IOwnerEnvelopeStore owners,
    IMuseGrantStore grants,
    Vault vault,
    TimeProvider clock)
    : IRequestHandler<MuseGrantsConfigureMuseGrantCommand, string>
{
    public Task<string> Handle(MuseGrantsConfigureMuseGrantCommand command, CancellationToken ct) =>
        attempts.Attempt("muse", async () =>
        {
            var request = command.Request;
            await Reauthenticate(request.Passphrase, ct);
            var token = request.Enabled ? Crypto.Token() : "";
            var expiry = clock.GetUtcNow().AddDays(request.Enabled ? 1 : 0);
            await grants.Save(new Grant(Crypto.Digest(token), expiry), ct);
            return token;
        }, ct);

    private async Task Reauthenticate(string passphrase, CancellationToken ct)
    {
        var (_, owner) = await owners.Read(ct);
        var dek = await owner.Unlock(passphrase);
        try
        {
            if (!vault.Matches(dek))
                throw ApiErrorException.Denied;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
        }
    }
}
