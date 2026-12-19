using System.Text.Json;
using System.Text.Json.Serialization;

namespace DayByDay.Models.Mail.Dtos.Mail;

public sealed record MailPushMessageDto(string Data, string? MessageId = null)
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }
}
