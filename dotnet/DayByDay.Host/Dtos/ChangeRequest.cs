namespace DayByDay.Host;

public sealed record ChangeRequest(string Passphrase, string NewPassphrase, int IdleMinutes);
