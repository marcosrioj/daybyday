using System.Text.Json;
namespace DayByDay.Host;

public sealed record FactorRequest(bool Enabled, string Passphrase, JsonElement Credential);
