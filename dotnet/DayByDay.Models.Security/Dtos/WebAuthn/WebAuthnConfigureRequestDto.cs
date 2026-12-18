using System.Text.Json;

namespace DayByDay.Models.Security.Dtos.WebAuthn;

public sealed class WebAuthnConfigureRequestDto
{
    public required bool Enabled
    {
        get; init;
    }
    public required string Passphrase
    {
        get; init;
    }
    public required JsonElement Credential
    {
        get; init;
    }
}
