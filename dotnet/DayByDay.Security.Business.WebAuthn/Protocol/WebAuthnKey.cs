namespace DayByDay.Security.Business.WebAuthn.Protocol;

internal sealed record WebAuthnKey(
    byte[] Id,
    byte[] User,
    byte[] PublicKey,
    uint Counter,
    bool BackupEligible
);
