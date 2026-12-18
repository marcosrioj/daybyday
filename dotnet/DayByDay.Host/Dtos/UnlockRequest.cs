namespace DayByDay.Host;

public sealed record UnlockRequest(string Passphrase, System.Text.Json.JsonElement? Assertion = null);
