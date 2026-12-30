using System.Text.Json;
using System.Text.Json.Serialization;

namespace DayByDay.Models.Messages.Dtos.Email;

public sealed record EmailPushMessageDto(string Data, string? MessageId = null)
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }
}
