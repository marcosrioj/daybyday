using System.Text.Json;

namespace DayByDay.Models.Security.Dtos.WebAuthn;

public sealed class WebAuthnOptionsDto
{
    public required bool Required
    {
        get; init;
    }
    public JsonElement? Options
    {
        get; init;
    }
}
