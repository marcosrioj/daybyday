using System.Text.Json;

namespace DayByDay.Security.Portal.Business.WebAuthn.Abstractions;

public interface IWebAuthnCeremony
{
    JsonElement RegisterOptions();
    JsonElement Options(bool disable = false);
    Task<byte[]> Register(JsonElement input, CancellationToken ct);
    Task<byte[]> Verify(byte[] factor, JsonElement? assertion, CancellationToken ct, bool disable = false);
}
