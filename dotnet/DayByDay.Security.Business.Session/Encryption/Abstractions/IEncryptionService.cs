using DayByDay.Models.Security.Dtos.Encryption;

namespace DayByDay.Security.Business.Session.Encryption.Abstractions;

public interface IEncryptionService
{
    Task<EncryptionDto> Status(CancellationToken ct);

    // Creates the user's key, or changes it, and encrypts everything they keep with it.
    Task<bool> ChangeKey(CancellationToken ct);
}
