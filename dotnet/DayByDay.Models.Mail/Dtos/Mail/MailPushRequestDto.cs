using System.Text.Json;
using System.Text.Json.Serialization;

namespace DayByDay.Models.Mail.Dtos.Mail;

// Google Cloud Pub/Sub push envelope. Unknown provider fields are accepted and ignored.
public sealed record MailPushRequestDto(MailPushMessageDto Message, string Subscription)
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }
}
