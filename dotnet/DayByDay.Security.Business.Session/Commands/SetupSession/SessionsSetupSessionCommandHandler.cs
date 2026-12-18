using System.Security.Cryptography;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Notifications;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Common.Persistence.Models;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.SetupSession;

public sealed class SessionsSetupSessionCommandHandler(
    ISecurityAttemptGuard attempts,
    IOwnerEnvelopeStore owners,
    Machine machine,
    Vault vault,
    TimeProvider clock,
    VaultUnlockNotifier notifier
) : IRequestHandler<SessionsSetupSessionCommand, string>
{
    private const int InitialIdleMinutes = 5;

    public Task<string> Handle(SessionsSetupSessionCommand command, CancellationToken ct) =>
        attempts.Attempt(
            "setup",
            async () =>
            {
                var session = await CreateOwner(command.Request, command.InitialMcpKeyHash, ct);
                await notifier.Notify(ct);
                return session;
            },
            ct
        );

    private async Task<string> CreateOwner(
        SessionSetupRequestDto request,
        string mcpKeyHash,
        CancellationToken ct
    )
    {
        if (
            !Crypto.Equal(Crypto.Digest(request.Bootstrap), machine.Read("bootstrap.sha256"))
            || await owners.Exists(ct)
        )
        {
            throw ApiErrorException.Denied;
        }

        var kit = new byte[32];
        var dek = RandomNumberGenerator.GetBytes(32);
        try
        {
            ValidateKit(request.RecoveryKey, kit);
            var initial = new Envelope(
                0,
                InitialIdleMinutes,
                [],
                [],
                Crypto.Seal(kit, "kit", dek),
                Crypto.Seal(dek, "sentinel", "DayByDay"u8)
            );
            var owner = await initial.Wrap(request.Passphrase, InitialIdleMinutes, dek);
            VerifyRecovery(owner, kit, dek);
            var grant = new Grant(Guid.NewGuid(), mcpKeyHash, [McpScopes.TodayRead], clock.GetUtcNow(), null);
            if (!await owners.TryInsert(owner, grant, ct))
            {
                throw ApiErrorException.Denied;
            }

            return vault.Start(dek, InitialIdleMinutes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kit);
            CryptographicOperations.ZeroMemory(dek);
        }
    }

    private void ValidateKit(string recoveryKey, byte[] kit)
    {
        if (
            !Convert.TryFromBase64String(recoveryKey, kit, out var size)
            || size != kit.Length
            || !Crypto.Equal(Convert.ToHexStringLower(SHA256.HashData(kit)), machine.Read("recovery.sha256"))
        )
        {
            throw ApiErrorException.Denied;
        }
    }

    private static void VerifyRecovery(Envelope owner, byte[] kit, byte[] dek)
    {
        var proof = owner.Recover(kit);
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(proof, dek))
            {
                throw ApiErrorException.Denied;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(proof);
        }
    }
}
