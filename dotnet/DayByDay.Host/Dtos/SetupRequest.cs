namespace DayByDay.Host;

public sealed record SetupRequest(string Bootstrap, string Passphrase, string RecoveryKey);
