namespace DayByDay.Security.Common.Persistence.Entities;

// One member's OpenAI Platform key and model choice. The payload is encrypted with the key that also protects the
// Google grants. That key never enters the database, so a dump or a backup alone does not reveal the OpenAI key.
public sealed class OpenAiKeyEntry
{
    public Guid UserId { get; set; }
    public required byte[] Payload { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
