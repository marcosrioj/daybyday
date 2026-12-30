using System.Text.Json;
using System.Text.Json.Serialization;

namespace DayByDay.Models.Messages.Dtos.Email;

// Google Cloud Pub/Sub push envelope. Unknown provider fields are accepted and ignored.
public sealed record EmailPushRequestDto(EmailPushMessageDto Message, string Subscription)
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }
}
