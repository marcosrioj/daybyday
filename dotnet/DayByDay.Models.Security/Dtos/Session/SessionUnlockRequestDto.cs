using System.Text.Json;

namespace DayByDay.Models.Security.Dtos.Session;

public sealed class SessionUnlockRequestDto
{
    public required string Passphrase
    {
        get; init;
    }
    public JsonElement? Assertion
    {
        get; init;
    }
}
