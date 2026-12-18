using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.Models;
using MediatR;

namespace DayByDay.Security.Business.McpGrant.Commands.ConfigureMcpGrant;

public sealed class McpGrantsConfigureMcpGrantCommandHandler(
    ISecurityAttemptGuard attempts,
    IOwnerEnvelopeStore owners,
    IMcpGrantStore grants,
    Vault vault,
    TimeProvider clock
) : IRequestHandler<McpGrantsConfigureMcpGrantCommand, string>
{
    public async Task<string> Handle(McpGrantsConfigureMcpGrantCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var emptyRevocation = !request.Enabled && request.Scopes is { Length: 0 };
        if (
            (!emptyRevocation && !McpScopes.IsValid(request.Scopes))
            || request.ExpiresInDays is not (0 or 1 or 30 or 90 or 365)
        )
        {
            throw new ApiErrorException("invalid_mcp_grant");
        }

        var (original, current) = await grants.Read(ct);
        if (current?.KeyId != request.ExpectedKeyId)
        {
            throw ApiErrorException.Conflict;
        }

        return await attempts.Attempt(
            "mcp_grants",
            async () =>
            {
                await Reauthenticate(request.Passphrase, ct);
                ct.ThrowIfCancellationRequested();
                if (!request.Enabled)
                {
                    if (current != null)
                    {
                        await grants.Save(original, null, ct);
                    }

                    return string.Empty;
                }

                var token = Crypto.Token();
                var createdUtc = clock.GetUtcNow();
                DateTimeOffset? expiresUtc =
                    request.ExpiresInDays == 0 ? null : createdUtc.AddDays(request.ExpiresInDays);
                var grant = new Grant(
                    Guid.NewGuid(),
                    Crypto.Digest(token),
                    [.. request.Scopes],
                    createdUtc,
                    expiresUtc
                );
                await grants.Save(original, grant, ct);
                return token;
            },
            ct
        );
    }

    private async Task Reauthenticate(string passphrase, CancellationToken ct)
    {
        if (passphrase is null)
        {
            throw ApiErrorException.Denied;
        }

        var (_, owner) = await owners.Read(ct);
        var dek = await owner.Unlock(passphrase);
        try
        {
            if (!vault.Matches(dek))
            {
                throw ApiErrorException.Denied;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
        }
    }
}
