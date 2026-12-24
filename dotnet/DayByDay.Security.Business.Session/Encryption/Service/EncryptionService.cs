using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Security.Dtos.Encryption;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Commands.ChangeEncryptionKey;
using DayByDay.Security.Business.Session.Encryption.Queries.GetEncryption;
using MediatR;

namespace DayByDay.Security.Business.Session.Encryption.Service;

internal sealed class EncryptionService(ISender sender) : IEncryptionService
{
    public async Task<EncryptionDto> Status(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Encryption.Status");
        return await sender.Send(new GetEncryptionQuery(), ct);
    }

    public async Task<bool> ChangeKey(CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Encryption.ChangeKey");
        return await sender.Send(new ChangeEncryptionKeyCommand(), ct);
    }
}
